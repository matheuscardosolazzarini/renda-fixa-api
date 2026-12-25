using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using FixedIncome.Tests.Shared;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.Tokens;

namespace FixedIncome.Api.Tests;

// RN-24 pelo que a API responde: JWKS próprio de cada teste e relógio controlado. As regras do cache em
// si, com todas as fronteiras, estão em SigningKeyCacheTests.
[Collection("PostgreSQL")]
public class SigningKeyHttpTests : ApiTestBase, IAsyncLifetime
{
    private const string Unavailable =
        """{"statusCode":503,"success":false,"message":"Não conseguimos confirmar o seu acesso agora. Espere um pouco e tente de novo.","data":null,"fields":[]}""";

    private const string Observed = "X-Test-Observed";

    private static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(10);
    private static readonly TestSigningKey First = new("primeira");
    private static readonly TestSigningKey Second = new("segunda");

    // Inicializadores de campo: rodam antes do construtor da base, que já monta o host com eles.
    private readonly JwksServerStub _server = Task.Run(JwksServerStub.StartAsync).GetAwaiter().GetResult();
    private readonly TimeProviderStub _time = new();
    private readonly ErrorLogCollectorStub _errors = new();
    private readonly ObservedRequestStartupFilterStub _observed = new();

    public SigningKeyHttpTests(PostgreSqlFixture postgres) : base(postgres) => _server.Publish(First);

    public Task InitializeAsync() => Task.CompletedTask;

    Task IAsyncLifetime.DisposeAsync() => _server.DisposeAsync().AsTask();

    // O ConfigureTestSettings roda no construtor da base: o servidor do campo já existe.
    protected override void ConfigureTestSettings(IWebHostBuilder builder)
    {
        builder.UseSetting("Auth:JwksUrl", _server.Url);
        builder.ConfigureLogging(logging => logging.AddProvider(_errors));
    }

    protected override void ConfigureTestServices(IServiceCollection services)
    {
        services.AddSingleton<TimeProvider>(_time);
        services.AddSingleton<IStartupFilter>(_observed);
    }

    [Theory]
    [InlineData("fora-do-ar")]
    [InlineData("lento")]
    [InlineData("pingando")]
    [InlineData("grande-com-content-length")]
    [InlineData("grande-sem-content-length")]
    [InlineData("html")]
    [InlineData("lista-vazia")]
    [InlineData("redirecionamento")]
    public async Task Sem_nenhuma_chave_a_falha_do_jwks_da_503_com_retry_after(string failure)
    {
        // Arrange
        await BreakAsync(failure);

        // Act
        using var response = await SendAsync(First);

        // Assert
        await AssertUnavailableAsync(response);
        Assert.Empty(_errors.Entries);
    }

    [Theory]
    [InlineData("fora-do-ar")]
    [InlineData("lento")]
    [InlineData("pingando")]
    [InlineData("grande-com-content-length")]
    [InlineData("grande-sem-content-length")]
    [InlineData("html")]
    [InlineData("lista-vazia")]
    [InlineData("redirecionamento")]
    public async Task Com_a_chave_em_cache_vencido_a_falha_do_jwks_mantem_o_200(string failure)
    {
        // Arrange
        await AssertStatusAsync(HttpStatusCode.OK, First);
        _time.Advance(Lifetime);
        await BreakAsync(failure);

        // Act
        using var cached = await SendAsync(First);
        // Só dá 503 se a última busca falhou: prova que a de cima de fato buscou.
        using var unknown = await SendAsync(Second);

        // Assert
        Assert.Equal(HttpStatusCode.OK, cached.StatusCode);
        await AssertUnavailableAsync(unknown);
    }

    [Fact]
    public async Task Chave_trocada_o_primeiro_token_novo_passa_e_o_antigo_e_recusado_depois()
    {
        // Arrange
        await AssertStatusAsync(HttpStatusCode.OK, First);
        _server.Publish(Second);
        _time.Advance(Interval);

        // Act
        using var added = await SendAsync(Second);
        using var removed = await SendAsync(First);

        // Assert
        Assert.Equal(HttpStatusCode.OK, added.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, removed.StatusCode);
    }

    [Fact]
    public async Task Cache_vencido_dois_pedidos_simultaneos_com_a_chave_retirada_recebem_401()
    {
        // Arrange
        await AssertStatusAsync(HttpStatusCode.OK, First);
        _time.Advance(Lifetime);
        var release = HoldResponses(Jwks(Second));

        // Act
        var one = SendAsync(First);
        var other = SendAsync(First);
        await _server.WaitForRequestsAsync(2);
        await Task.Delay(200);
        var answeredBeforeTheKeys = one.IsCompleted || other.IsCompleted;
        release.SetResult();
        var responses = await Task.WhenAll(one, other);

        // Assert
        Assert.False(answeredBeforeTheKeys);
        Assert.All(responses, response => Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode));
    }

    [Fact]
    public async Task Cache_vencido_com_o_jwks_fora_todos_esperam_a_primeira_falha_e_depois_so_um_por_busca()
    {
        // Arrange
        await AssertStatusAsync(HttpStatusCode.OK, First);
        _time.Advance(Lifetime);
        var firstRelease = HoldResponses(string.Empty, StatusCodes.Status500InternalServerError);

        // Act
        var together = Enumerable.Range(0, 4).Select(_ => SendAsync(First)).ToList();
        await _server.WaitForRequestsAsync(2);
        await Task.Delay(200);
        var answeredBeforeTheFailure = together.Count(request => request.IsCompleted);
        firstRelease.SetResult();
        var firstRound = await Task.WhenAll(together);
        var requestsInTheFirstRound = _server.RequestCount;

        _time.Advance(Interval);
        var secondRelease = HoldResponses(string.Empty, StatusCodes.Status500InternalServerError);
        var pending = Enumerable.Range(0, 4).Select(_ => SendAsync(First)).ToList();
        await _server.WaitForRequestsAsync(3);
        var secondRound = new List<HttpResponseMessage>();
        while (pending.Count > 1)
        {
            var done = await Task.WhenAny(pending).WaitAsync(TimeSpan.FromSeconds(2));
            pending.Remove(done);
            secondRound.Add(await done);
        }

        var testerWasWaiting = !pending[0].IsCompleted;
        secondRelease.SetResult();
        secondRound.Add(await pending[0]);

        // Assert
        Assert.Equal(0, answeredBeforeTheFailure);
        Assert.Equal(2, requestsInTheFirstRound);
        Assert.True(testerWasWaiting);
        Assert.All(firstRound.Concat(secondRound), r => Assert.Equal(HttpStatusCode.OK, r.StatusCode));
        Assert.Equal(3, _server.RequestCount);
    }

    [Fact]
    public async Task Kid_desconhecido_depois_de_falha_da_503_na_hora_e_dentro_do_intervalo()
    {
        // Arrange
        await AssertStatusAsync(HttpStatusCode.OK, First);
        _server.RespondWith(string.Empty, StatusCodes.Status500InternalServerError);
        _time.Advance(Interval);

        // Act
        using var right = await SendAsync(Second);
        _time.Advance(Interval - TimeSpan.FromTicks(1));
        using var within = await SendAsync(Second);

        // Assert
        await AssertUnavailableAsync(right);
        await AssertUnavailableAsync(within);
        Assert.Equal(2, _server.RequestCount);
    }

    [Fact]
    public async Task Kid_desconhecido_depois_de_busca_boa_da_401()
    {
        // Arrange
        await AssertStatusAsync(HttpStatusCode.OK, First);

        // Act
        using var response = await SendAsync(Second);

        // Assert
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.False(response.Headers.Contains("Retry-After"));
    }

    [Theory]
    [InlineData("kty")]
    [InlineData("crv")]
    [InlineData("use")]
    [InlineData("alg")]
    [InlineData("kid-vazio")]
    [InlineData("ponto-fora-da-curva")]
    public async Task Token_de_chave_que_nao_serve_e_recusado_e_o_da_chave_boa_passa(string defect)
    {
        // Arrange
        var bad = Second.Jwk();
        switch (defect)
        {
            case "kty":
                bad["kty"] = "RSA";
                break;
            case "crv":
                bad["crv"] = "P-384";
                break;
            case "use":
                bad["use"] = "enc";
                break;
            case "alg":
                bad["alg"] = "ES384";
                break;
            case "kid-vazio":
                bad["kid"] = string.Empty;
                break;
            default:
                var y = Base64UrlEncoder.DecodeBytes((string)bad["y"]!);
                y[^1] ^= 1;
                bad["y"] = Base64UrlEncoder.Encode(y);
                break;
        }

        _server.RespondWith(JwksServerStub.Document(First.Jwk(), bad));

        // Act
        using var good = await SendAsync(First);
        using var ignored = await SendAsync(Second);

        // Assert
        Assert.Equal(HttpStatusCode.OK, good.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, ignored.StatusCode);
    }

    [Theory]
    [InlineData("kid-repetido")]
    [InlineData("chave-nula")]
    [InlineData("charset-invalido")]
    public async Task Jwks_ilegivel_da_503_com_uma_busca_e_a_api_volta_quando_ele_volta(string failure)
    {
        // Arrange
        var repeated = Second.Jwk();
        repeated["kid"] = First.Kid;
        _server.RespondWith(
            failure == "kid-repetido" ? JwksServerStub.Document(First.Jwk(), repeated) : """{"keys":[null]}""",
            contentType: failure == "charset-invalido" ? "application/json; charset=nao-existe" : "application/json");

        // Act
        var statuses = new List<HttpStatusCode>();
        for (var i = 0; i < 10; i++)
        {
            using var response = await SendAsync(First);
            statuses.Add(response.StatusCode);
        }

        var requestsWhileBroken = _server.RequestCount;
        _server.Publish(First);
        _time.Advance(Interval);
        using var recovered = await SendAsync(First);

        // Assert
        Assert.All(statuses, status => Assert.Equal(HttpStatusCode.ServiceUnavailable, status));
        Assert.Equal(1, requestsWhileBroken);
        Assert.Equal(HttpStatusCode.OK, recovered.StatusCode);
        Assert.Empty(_errors.Entries);
    }

    [Fact]
    public async Task Quem_comecou_a_busca_desiste_e_os_outros_recebem_a_resposta()
    {
        // Arrange
        var release = HoldResponses(Jwks(First));
        using var gaveUp = new CancellationTokenSource();
        var starter = SendAsync(First, observe: true, gaveUp.Token);
        await _server.WaitForRequestsAsync(1);
        var waiters = new[] { SendAsync(First), SendAsync(First) };
        await Task.Delay(200);

        // Act
        await gaveUp.CancelAsync();
        release.SetResult();
        var responses = await Task.WhenAll(waiters);
        await _observed.Served.WaitAsync(Limit);

        // Assert
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => starter);
        Assert.All(responses, response => Assert.Equal(HttpStatusCode.OK, response.StatusCode));
        Assert.Equal(1, _server.RequestCount);
        Assert.Empty(_errors.Entries);
    }

    [Fact]
    public async Task Quem_desiste_esperando_a_chave_fica_com_499_e_sem_log_de_erro()
    {
        // Arrange
        var release = HoldResponses(Jwks(First));
        using var gaveUp = new CancellationTokenSource();
        var starter = SendAsync(First);
        await _server.WaitForRequestsAsync(1);
        var waiter = SendAsync(First, observe: true, gaveUp.Token);
        await _observed.Arrived.WaitAsync(Limit);
        await Task.Delay(200);

        // Act
        await gaveUp.CancelAsync();
        // A busca continua parada: quem desistiu não pode depender dela para terminar.
        var status = await _observed.Served.WaitAsync(TimeSpan.FromSeconds(2));
        release.SetResult();
        using var response = await starter;

        // Assert
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => waiter);
        Assert.Equal(StatusCodes.Status499ClientClosedRequest, status);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Empty(_errors.Entries);
    }

    [Fact]
    public async Task Com_o_jwks_sem_responder_as_rotas_publicas_respondem_sem_esperar_a_busca()
    {
        // Arrange
        await BreakAsync("lento");
        var token = new TestToken(First, TestIdentityProvider.AccountId).Encode();
        using var client = CreateAnonymousClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        // Act
        using var health = await client.GetAsync("/health");
        using var indexes = await client.GetAsync("/api/indexes/Cdi?from=2026-01-01&to=2026-01-31");

        // Assert
        Assert.Equal(HttpStatusCode.OK, health.StatusCode);
        Assert.Equal(HttpStatusCode.OK, indexes.StatusCode);
        Assert.Equal(0, _server.RequestCount);
    }

    [Theory]
    [InlineData("abc")]
    [InlineData("a.b.c")]
    [InlineData("sem-kid")]
    public async Task Texto_que_nao_e_jwt_ou_sem_kid_da_401_sem_busca(string tokenCase)
    {
        // Arrange
        await BreakAsync("lento");
        var withoutKid = new TestToken(First, TestIdentityProvider.AccountId);
        withoutKid.Header.Remove("kid");
        using var client = CreateAnonymousClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer", tokenCase == "sem-kid" ? withoutKid.Encode() : tokenCase);

        // Act
        using var response = await client.GetAsync("/api/assets");

        // Assert
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal(0, _server.RequestCount);
    }

    private static string Jwks(params TestSigningKey[] keys) =>
        JwksServerStub.Document(keys.Select(key => (object)key.Jwk()).ToArray());

    private async Task<HttpResponseMessage> SendAsync(
        TestSigningKey key, bool observe = false, CancellationToken cancellationToken = default)
    {
        using var client = CreateAnonymousClient();
        var request = new HttpRequestMessage(HttpMethod.Get, "/api/assets");
        request.Headers.Authorization = new AuthenticationHeaderValue(
            "Bearer", new TestToken(key, TestIdentityProvider.AccountId).Encode());
        if (observe)
        {
            request.Headers.Add(Observed, "1");
        }

        return await client.SendAsync(request, cancellationToken);
    }

    private async Task AssertStatusAsync(HttpStatusCode expected, TestSigningKey key)
    {
        using var response = await SendAsync(key);
        Assert.Equal(expected, response.StatusCode);
    }

    private static async Task AssertUnavailableAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Equal(Unavailable, await response.Content.ReadAsStringAsync());
        Assert.Equal("5", Assert.Single(response.Headers.GetValues("Retry-After")));
        Assert.False(response.Headers.Contains("WWW-Authenticate"));
    }

    // As respostas ficam paradas até o teste liberar, o que precisa acontecer antes do prazo de 3 segundos.
    private TaskCompletionSource HoldResponses(string body, int status = StatusCodes.Status200OK)
    {
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _server.Respond(async context =>
        {
            await release.Task;
            await JwksServerStub.WriteAsync(context, body, status);
        });

        return release;
    }

    private async Task BreakAsync(string failure)
    {
        // Se fosse aceita, qualquer resposta com chave traria a primeira e a segunda.
        var good = Jwks(First, Second);

        switch (failure)
        {
            case "fora-do-ar":
                await _server.DisposeAsync();
                break;
            case "lento":
                _server.Respond(context => Task.Delay(Timeout.Infinite, context.RequestAborted));
                break;
            case "pingando":
                _server.Respond(async context =>
                {
                    while (!context.RequestAborted.IsCancellationRequested)
                    {
                        await context.Response.WriteAsync(" ", context.RequestAborted);
                        await context.Response.Body.FlushAsync(context.RequestAborted);
                        await Task.Delay(100, context.RequestAborted);
                    }
                });
                break;
            case "grande-com-content-length":
                _server.RespondWith(good.PadRight(64 * 1024 + 1));
                break;
            case "grande-sem-content-length":
                _server.Respond(context => context.Response.WriteAsync(good.PadRight(64 * 1024 + 1)));
                break;
            case "html":
                _server.RespondWith("<html><body>Login</body></html>", contentType: "text/html");
                break;
            case "lista-vazia":
                _server.RespondWith("""{"keys":[]}""");
                break;
            case "redirecionamento":
                _server.Respond(context =>
                {
                    if (context.Request.Query.ContainsKey("seguido"))
                    {
                        return JwksServerStub.WriteAsync(context, good);
                    }

                    context.Response.Redirect("/outro?seguido=1");
                    return Task.CompletedTask;
                });
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(failure), failure, null);
        }
    }

    private sealed class TimeProviderStub : TimeProvider
    {
        private long _timestamp = TimeSpan.TicksPerDay;

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;

        public override long GetTimestamp() => Interlocked.Read(ref _timestamp);

        public void Advance(TimeSpan time) => Interlocked.Add(ref _timestamp, time.Ticks);
    }

    // O pedido cancelado não devolve resposta ao cliente: a chegada e o status são lidos no servidor.
    private sealed class ObservedRequestStartupFilterStub : IStartupFilter
    {
        private readonly TaskCompletionSource _arrived = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource<int> _served = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task Arrived => _arrived.Task;

        public Task<int> Served => _served.Task;

        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use(async (context, nextMiddleware) =>
            {
                var observed = context.Request.Headers.ContainsKey(Observed);
                if (observed)
                {
                    _arrived.TrySetResult();
                }

                await nextMiddleware(context);

                if (observed)
                {
                    _served.TrySetResult(context.Response.StatusCode);
                }
            });
            next(app);
        };
    }

    private sealed class ErrorLogCollectorStub : ILoggerProvider, ILogger
    {
        private readonly ConcurrentQueue<string> _entries = new();

        public IReadOnlyCollection<string> Entries => _entries.ToArray();

        public ILogger CreateLogger(string categoryName) => this;

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Error;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (logLevel >= LogLevel.Error)
            {
                _entries.Enqueue($"{formatter(state, exception)} {exception}");
            }
        }

        public void Dispose()
        {
        }
    }
}
