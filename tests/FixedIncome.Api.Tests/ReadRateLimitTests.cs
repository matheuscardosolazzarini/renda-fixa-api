using System.Net;
using System.Net.Http.Json;
using FixedIncome.Application.Common;
using FixedIncome.Application.DTOs;
using FixedIncome.Application.UseCases;
using FixedIncome.Tests.Shared;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;

namespace FixedIncome.Api.Tests;

[Collection("PostgreSQL")]
public class ReadRateLimitTests(PostgreSqlFixture postgres) : ApiTestBase(postgres)
{
    private const string ReadMessage = "Foram muitas consultas em pouco tempo. Espere um minuto e tente de novo.";

    [Fact]
    public async Task Leitura_acima_do_limite_recebe_429_com_a_mensagem_de_consultas_e_retry_after()
    {
        // Arrange
        for (var index = 0; index < 3; index++)
        {
            Assert.Equal(HttpStatusCode.OK, (await Client.GetAsync("/api/assets")).StatusCode);
        }

        // Act
        var rejected = await Client.GetAsync("/api/portfolio/summary");

        // Assert
        Assert.Equal(HttpStatusCode.TooManyRequests, rejected.StatusCode);
        Assert.True(rejected.Headers.TryGetValues("Retry-After", out var retryAfter));
        Assert.InRange(int.Parse(Assert.Single(retryAfter)), 1, 60);
        using var json = await ReadJsonAsync(rejected);
        Assert.Equal(429, json.RootElement.GetProperty("statusCode").GetInt32());
        Assert.False(json.RootElement.GetProperty("success").GetBoolean());
        Assert.Equal(ReadMessage, json.RootElement.GetProperty("message").GetString());
        Assert.Empty(json.RootElement.GetProperty("fields").EnumerateArray());
    }

    [Fact]
    public async Task Health_nao_tem_limite()
    {
        // Arrange
        var healthResponses = new List<HttpResponseMessage>();
        for (var index = 0; index < 10; index++)
        {
            healthResponses.Add(await Client.GetAsync("/health"));
        }

        var reads = new List<HttpStatusCode>();
        for (var index = 0; index < 4; index++)
        {
            reads.Add((await Client.GetAsync("/api/assets")).StatusCode);
        }

        // Act
        healthResponses.Add(await Client.GetAsync("/health"));

        // Assert
        Assert.All(healthResponses, response => Assert.Equal(HttpStatusCode.OK, response.StatusCode));
        Assert.Equal(
            [HttpStatusCode.OK, HttpStatusCode.OK, HttpStatusCode.OK, HttpStatusCode.TooManyRequests], reads);
    }

    [Fact]
    public async Task Escrita_nao_gasta_o_limite_de_leituras()
    {
        // Arrange: a primeira requisição é de escrita, com o limite dela esgotado.
        var writes = new List<HttpStatusCode>();
        for (var index = 0; index < 3; index++)
        {
            writes.Add((await Client.PostAsJsonAsync(
                "/api/assets", WriteRateLimitTestRequests.CreateAssetRequest())).StatusCode);
        }

        // Act
        var reads = new List<HttpStatusCode>();
        for (var index = 0; index < 4; index++)
        {
            reads.Add((await Client.GetAsync("/api/assets")).StatusCode);
        }

        // Assert
        Assert.Equal(
            [HttpStatusCode.Created, HttpStatusCode.Created, HttpStatusCode.TooManyRequests], writes);
        Assert.Equal(
            [HttpStatusCode.OK, HttpStatusCode.OK, HttpStatusCode.OK, HttpStatusCode.TooManyRequests], reads);
    }

    protected override void ConfigureTestSettings(IWebHostBuilder builder)
    {
        builder.UseSetting("RateLimiting:ReadsPerMinute", "3");
        builder.UseSetting("RateLimiting:WritesPerMinute", "2");
    }
}

[Collection("PostgreSQL")]
public class ForwardedReadRateLimitTests(PostgreSqlFixture postgres) : ApiTestBase(postgres)
{
    [Fact]
    public async Task Leituras_de_ips_diferentes_tem_limites_separados()
    {
        // Arrange
        using var firstClient = CreateClientWithForwardedIp("198.51.100.1");
        using var secondClient = CreateClientWithForwardedIp("198.51.100.2");
        await firstClient.GetAsync("/api/assets");
        await firstClient.GetAsync("/api/assets");

        // Act
        var second = await secondClient.GetAsync("/api/assets");
        var firstRejected = await firstClient.GetAsync("/api/assets");

        // Assert
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, firstRejected.StatusCode);
    }

    protected override void ConfigureTestSettings(IWebHostBuilder builder)
    {
        builder.UseSetting("RateLimiting:ReadsPerMinute", "2");
        builder.UseSetting("ForwardedHeaders:KnownNetworks:0", "10.0.0.0/8");
    }

    protected override void ConfigureTestServices(IServiceCollection services) =>
        services.AddSingleton<IStartupFilter>(new RemoteIpStartupFilter(IPAddress.Parse("10.0.0.5")));

    private HttpClient CreateClientWithForwardedIp(string ip)
    {
        var client = CreateClient();
        client.DefaultRequestHeaders.Add("X-Forwarded-For", ip);
        return client;
    }
}

[Collection("PostgreSQL")]
public class ConcurrentReadLimitTests(PostgreSqlFixture postgres) : ApiTestBase(postgres)
{
    private const string ReadMessage = "Foram muitas consultas em pouco tempo. Espere um minuto e tente de novo.";
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(30);

    // Inicializados antes do construtor base, que já monta o host com eles.
    private readonly HoldingUseCaseStub _useCase = new();
    private readonly ArrivalsStartupFilterStub _arrivals = new();
    private readonly ErrorLogCollectorStub _logs = new();

    protected override void ConfigureTestSettings(IWebHostBuilder builder) =>
        builder.ConfigureLogging(logging => logging.AddProvider(_logs));

    protected override void ConfigureTestServices(IServiceCollection services)
    {
        services.RemoveAll<IGetAllAssetsUseCase>();
        services.AddSingleton<IGetAllAssetsUseCase>(_useCase);
        services.AddSingleton<IStartupFilter>(_arrivals);
    }

    [Fact]
    public async Task Cento_e_trinta_e_seis_leituras_no_mesmo_instante_passam_e_a_seguinte_e_recusada()
    {
        // Arrange
        await AquecerAsync();
        var held = Enumerable.Range(0, 136).Select(_ => Client.GetAsync("/api/assets")).ToList();
        try
        {
            await EsperarAsync(() => _arrivals.Arrived == 136 && _useCase.Entered >= 8);

            // Act
            var rejected = await Client.GetAsync("/api/assets").WaitAsync(Limit);
            var health = await Client.GetAsync("/health").WaitAsync(Limit);
            var write = await Client.PostAsJsonAsync(
                "/api/assets", WriteRateLimitTestRequests.CreateAssetRequest()).WaitAsync(Limit);
            var executingWhileFull = _useCase.Entered;
            var finishedWhileFull = held.Count(request => request.IsCompleted);
            _useCase.Release();
            var responses = await Task.WhenAll(held).WaitAsync(Limit);

            // Assert
            Assert.Equal(8, executingWhileFull);
            Assert.Equal(0, finishedWhileFull);
            Assert.All(responses, response => Assert.Equal(HttpStatusCode.OK, response.StatusCode));
            Assert.Equal(HttpStatusCode.TooManyRequests, rejected.StatusCode);
            using var json = await ReadJsonAsync(rejected);
            Assert.Equal(ReadMessage, json.RootElement.GetProperty("message").GetString());
            Assert.Equal(HttpStatusCode.OK, health.StatusCode);
            Assert.Equal(HttpStatusCode.Created, write.StatusCode);
        }
        finally
        {
            _useCase.Release();
        }
    }

    // Fixa o limite simultâneo antes do por minuto: na ordem inversa, a leitura que espera na fila é
    // contada duas vezes. Também fixa o padrão de 1200 por minuto.
    [Fact]
    public async Task Leitura_que_esperou_na_fila_conta_uma_vez_no_limite_por_minuto()
    {
        // Arrange
        await AquecerAsync();
        var held = Enumerable.Range(0, 9).Select(_ => Client.GetAsync("/api/assets")).ToList();
        try
        {
            await EsperarAsync(() => _arrivals.Arrived == 9 && _useCase.Entered >= 8);
            var executingWhileFull = _useCase.Entered;
            _useCase.Release();
            var queued = await Task.WhenAll(held).WaitAsync(Limit);
            // Antes de olhar os status: num 500, é o log que diz a causa.
            Assert.Empty(_logs.Errors);

            // Act
            var following = new List<HttpStatusCode>();
            for (var index = 0; index < 1191; index++)
            {
                following.Add((await Client.GetAsync("/api/assets")).StatusCode);
            }
            var rejected = await Client.GetAsync("/api/assets");

            // Assert
            Assert.Equal(8, executingWhileFull);
            Assert.All(queued, response => Assert.Equal(HttpStatusCode.OK, response.StatusCode));
            Assert.All(following, status => Assert.Equal(HttpStatusCode.OK, status));
            Assert.Equal(HttpStatusCode.TooManyRequests, rejected.StatusCode);
        }
        finally
        {
            _useCase.Release();
        }
    }

    [Fact]
    public async Task O_limite_simultaneo_e_separado_por_ip()
    {
        // Arrange
        await AquecerAsync();
        using var otherClient = CreateClient();
        otherClient.DefaultRequestHeaders.Add(ArrivalsStartupFilterStub.IpHeader, "198.51.100.7");
        var held = Enumerable.Range(0, 8).Select(_ => Client.GetAsync("/api/assets")).ToList();
        try
        {
            await EsperarAsync(() => _arrivals.Arrived == 8 && _useCase.Entered == 8);

            // Act
            var other = otherClient.GetAsync("/api/assets");
            held.Add(other);
            await EsperarAsync(() => _useCase.Entered == 9);

            // Assert
            Assert.False(other.IsCompleted);
        }
        finally
        {
            _useCase.Release();
            await Task.WhenAll(held).WaitAsync(Limit);
        }
    }

    [Fact]
    public async Task Quem_desiste_enquanto_espera_na_fila_libera_o_lugar_sem_429_nem_log_de_erro()
    {
        // Arrange
        await AquecerAsync();
        var held = Enumerable.Range(0, 135).Select(_ => Client.GetAsync("/api/assets")).ToList();
        try
        {
            await EsperarAsync(() => _arrivals.Arrived == 135 && _useCase.Entered >= 8);
            using var cancellation = new CancellationTokenSource();
            var message = new HttpRequestMessage(HttpMethod.Get, "/api/assets");
            message.Headers.Add(ArrivalsStartupFilterStub.ObservedHeader, "1");
            var givenUp = Client.SendAsync(message, cancellation.Token);
            await EsperarAsync(() => _arrivals.Arrived == 136);

            // Act
            cancellation.Cancel();
            var serverStatus = await _arrivals.Observed.WaitAsync(Limit);
            held.Add(Client.GetAsync("/api/assets"));
            await EsperarAsync(() => _arrivals.Arrived == 137);
            var rejected = await Client.GetAsync("/api/assets").WaitAsync(Limit);
            _useCase.Release();
            var responses = await Task.WhenAll(held).WaitAsync(Limit);

            // Assert
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => givenUp);
            Assert.NotEqual(429, serverStatus);
            Assert.All(responses, response => Assert.Equal(HttpStatusCode.OK, response.StatusCode));
            Assert.Equal(HttpStatusCode.TooManyRequests, rejected.StatusCode);
            Assert.Equal(136, _useCase.Entered);
            Assert.Empty(_logs.Errors);
        }
        finally
        {
            _useCase.Release();
        }
    }

    // A primeira requisição monta o roteamento de forma assíncrona; depois dela, cada leitura chega ao
    // limitador antes de o filtro contá-la.
    private async Task AquecerAsync() => await Client.GetAsync("/health");

    private static async Task EsperarAsync(Func<bool> condition)
    {
        using var timeout = new CancellationTokenSource(Limit);
        while (!condition())
        {
            await Task.Delay(10, timeout.Token);
        }
    }

    private sealed class HoldingUseCaseStub : IGetAllAssetsUseCase
    {
        private readonly TaskCompletionSource _release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _entered;

        public int Entered => Volatile.Read(ref _entered);

        public void Release() => _release.TrySetResult();

        public async Task<ApiResponse<IEnumerable<AssetResponse>>> ExecuteAsync(Guid ownerId)
        {
            Interlocked.Increment(ref _entered);
            await _release.Task;
            return ApiResponse<IEnumerable<AssetResponse>>.Ok([]);
        }
    }

    // Conta as leituras que já passaram pelo limitador: executando ou esperando na fila.
    private sealed class ArrivalsStartupFilterStub : IStartupFilter
    {
        public const string IpHeader = "X-Test-Ip";
        public const string ObservedHeader = "X-Test-Observed";

        private readonly TaskCompletionSource<int> _observed = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _arrived;

        public int Arrived => Volatile.Read(ref _arrived);

        public Task<int> Observed => _observed.Task;

        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use(async (context, nextMiddleware) =>
            {
                if (context.Request.Headers.TryGetValue(IpHeader, out var ip))
                {
                    context.Connection.RemoteIpAddress = IPAddress.Parse(ip.ToString());
                }

                var rest = nextMiddleware(context);
                if (HttpMethods.IsGet(context.Request.Method) && context.Request.Path == "/api/assets")
                {
                    Interlocked.Increment(ref _arrived);
                }

                await rest;

                if (context.Request.Headers.ContainsKey(ObservedHeader))
                {
                    _observed.TrySetResult(context.Response.StatusCode);
                }
            });
            next(app);
        };
    }

    private sealed class ErrorLogCollectorStub : ILoggerProvider, ILogger
    {
        private readonly List<string> _errors = [];

        public IReadOnlyList<string> Errors
        {
            get
            {
                lock (_errors)
                {
                    return _errors.ToList();
                }
            }
        }

        public ILogger CreateLogger(string categoryName) => this;

        public void Dispose()
        {
        }

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Error;

        public void Log<TState>(
            LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (logLevel < LogLevel.Error)
            {
                return;
            }

            lock (_errors)
            {
                _errors.Add($"{formatter(state, exception)} {exception}");
            }
        }
    }
}
