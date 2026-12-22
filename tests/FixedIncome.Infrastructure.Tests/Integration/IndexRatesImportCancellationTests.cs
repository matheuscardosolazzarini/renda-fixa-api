using System.Collections.Concurrent;
using System.Net;
using System.Text;
using FixedIncome.Application;
using FixedIncome.Application.Providers;
using FixedIncome.Domain.Enums;
using FixedIncome.Infrastructure.Context;
using FixedIncome.Infrastructure.Jobs;
using FixedIncome.Infrastructure.Providers;
using FixedIncome.Infrastructure.Tests.Providers;
using FixedIncome.Tests.Shared;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http.Resilience;
using Microsoft.Extensions.Logging;

namespace FixedIncome.Infrastructure.Tests.Integration;

// Desligamento no meio da importação, com o cliente de AddInfrastructure e os limites de produção
// (30 s por tentativa): parar antes disso só é possível se o token chegar à consulta.
[Collection("PostgreSQL")]
public sealed class IndexRatesImportCancellationTests : IDisposable
{
    // Bem abaixo dos 30 s de uma tentativa, com folga para o CI.
    private static readonly TimeSpan StopLimit = TimeSpan.FromSeconds(10);

    private static readonly TimeSpan SetupLimit = TimeSpan.FromSeconds(30);

    private static readonly DateTimeOffset UtcNow = new(2025, 4, 30, 12, 0, 0, TimeSpan.Zero);

    private readonly PostgreSqlFixture _fixture;
    private readonly string _connectionString;
    private readonly LogCaptureStub _log = new();

    public IndexRatesImportCancellationTests(PostgreSqlFixture fixture)
    {
        _fixture = fixture;
        _connectionString = fixture.CreateDatabase();
    }

    [Fact]
    public async Task Parar_durante_a_leitura_de_um_corpo_que_nao_termina_encerra_logo_sem_falha_nem_gravacao()
    {
        // Arrange
        await using var server = new SlowSgsServerStub(slowResponses: int.MaxValue);
        await using var provider = BuildProvider(server.Url);
        using var job = CreateJob(provider);
        await job.StartAsync(CancellationToken.None);
        await WaitUntilAsync(() => server.Requests == 1);

        // Act
        var (stopped, logged) = await StopAsync(job);

        // Assert
        Assert.True(stopped, $"O job não parou em {StopLimit.TotalSeconds:0} s.");
        Assert.DoesNotContain(logged, e => e.Level >= LogLevel.Warning);
        Assert.Equal(TaskStatus.RanToCompletion, job.ExecuteTask!.Status);
        Assert.Equal(1, server.Requests);
        Assert.Empty(await ReadDatesAsync(IndexType.Cdi));
        Assert.Empty(await ReadDatesAsync(IndexType.Ipca));
    }

    [Fact]
    public async Task Parar_durante_a_espera_entre_tentativas_encerra_logo_sem_falha_nem_gravacao()
    {
        // Arrange
        var handler = new SgsHandlerStub((_, _) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)));
        await using var provider = BuildProvider(null, handler, options =>
        {
            options.Retry.Delay = TimeSpan.FromSeconds(60);
            options.Retry.UseJitter = false;
            options.TotalRequestTimeout.Timeout = TimeSpan.FromSeconds(120);
        });
        using var job = CreateJob(provider);
        await job.StartAsync(CancellationToken.None);
        // O aviso da tentativa que falhou sai logo antes da espera.
        await WaitUntilAsync(() => _log.Entries.Any(e => e.Message.Contains("OnRetry")));

        // Act
        var (stopped, logged) = await StopAsync(job);

        // Assert
        Assert.True(stopped, $"O job não parou em {StopLimit.TotalSeconds:0} s.");
        Assert.DoesNotContain(logged, e => e.Level >= LogLevel.Warning);
        Assert.DoesNotContain(_log.Entries, e => e.Message.StartsWith("Falha"));
        Assert.Equal(1, handler.Requests);
        Assert.Empty(await ReadDatesAsync(IndexType.Cdi));
        Assert.Empty(await ReadDatesAsync(IndexType.Ipca));
    }

    [Fact]
    public async Task Parar_na_consulta_do_ipca_mantem_o_cdi_inteiro_e_nao_registra_falha()
    {
        // Arrange
        var ipcaRequested = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var handler = new SgsHandlerStub(async (request, cancellationToken) =>
        {
            if (request.RequestUri!.AbsolutePath.Contains("bcdata.sgs.433"))
            {
                ipcaRequested.TrySetResult();
                await Task.Delay(System.Threading.Timeout.Infinite, cancellationToken);
            }

            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(
                    """[{"data":"16/04/2025","valor":"0.055132"},{"data":"17/04/2025","valor":"0.055133"}]""",
                    Encoding.UTF8, "application/json")
            };
        });
        await using var provider = BuildProvider(null, handler);
        using var job = CreateJob(provider);
        await job.StartAsync(CancellationToken.None);
        await ipcaRequested.Task.WaitAsync(SetupLimit);

        // Act
        var (stopped, logged) = await StopAsync(job);

        // Assert
        Assert.True(stopped, $"O job não parou em {StopLimit.TotalSeconds:0} s.");
        Assert.DoesNotContain(logged, e => e.Level >= LogLevel.Warning);
        Assert.DoesNotContain(_log.Entries, e => e.Level >= LogLevel.Warning);
        Assert.Equal(
            new[] { new DateOnly(2025, 4, 16), new DateOnly(2025, 4, 17) },
            await ReadDatesAsync(IndexType.Cdi));
        Assert.Empty(await ReadDatesAsync(IndexType.Ipca));
    }

    [Fact]
    public async Task Estouro_do_limite_de_tempo_sem_desligamento_continua_registrado_como_falha()
    {
        // Arrange
        await using var server = new SlowSgsServerStub(slowResponses: int.MaxValue);
        await using var provider = BuildProvider(server.Url, configure: options =>
        {
            options.AttemptTimeout.Timeout = TimeSpan.FromMilliseconds(500);
            options.Retry.Delay = TimeSpan.Zero;
            options.Retry.UseJitter = false;
        });
        using var job = CreateJob(provider);

        // Act
        await job.StartAsync(CancellationToken.None);
        await WaitUntilAsync(() => _log.Entries.Any(e =>
            e.Level == LogLevel.Error && e.Message == "Falha ao importar as cotações de Cdi."));
        var (stopped, _) = await StopAsync(job);

        // Assert
        Assert.True(stopped, $"O job não parou em {StopLimit.TotalSeconds:0} s.");
        Assert.Empty(await ReadDatesAsync(IndexType.Cdi));
    }

    public void Dispose() => _fixture.DropDatabase(_connectionString);

    private ServiceProvider BuildProvider(
        Uri? sgsUrl, HttpMessageHandler? primaryHandler = null,
        Action<HttpStandardResilienceOptions>? configure = null)
    {
        var services = new ServiceCollection();
        services.AddLogging(logging => logging.AddProvider(_log));
        // Antes do AddApplication, que registra o relógio de produção com TryAdd.
        services.AddSingleton<TimeProvider>(new TimeProviderStub());
        services.AddApplication();
        services.AddInfrastructure(_connectionString, sgsUrl);
        if (primaryHandler is not null)
        {
            services.AddHttpClient<IIndexRateProvider, SgsIndexRateProvider>()
                .ConfigurePrimaryHttpMessageHandler(() => primaryHandler);
        }

        if (configure is not null)
        {
            services.Configure("IIndexRateProvider-standard", configure);
        }

        return services.BuildServiceProvider(validateScopes: true);
    }

    private static IndexRatesImportJob CreateJob(ServiceProvider provider) => new(
        provider.GetRequiredService<IServiceScopeFactory>(),
        provider.GetRequiredService<ILogger<IndexRatesImportJob>>(),
        TimeSpan.FromHours(1));

    // Devolve se parou no prazo e o que foi registrado a partir do pedido de parada.
    private async Task<(bool Stopped, List<(LogLevel Level, string Message)> Logged)> StopAsync(
        IndexRatesImportJob job)
    {
        var before = _log.Entries.Count;
        var stop = job.StopAsync(CancellationToken.None);
        var stopped = await Task.WhenAny(stop, Task.Delay(StopLimit)) == stop;

        return (stopped, _log.Entries.Skip(before).ToList());
    }

    private async Task<List<DateOnly>> ReadDatesAsync(IndexType type)
    {
        await using var context = new FixedIncomeDbContext(
            new DbContextOptionsBuilder<FixedIncomeDbContext>().UseNpgsql(_connectionString).Options);

        return await context.IndexRates
            .Where(r => r.IndexType == type)
            .OrderBy(r => r.ReferenceDate)
            .Select(r => r.ReferenceDate)
            .ToListAsync();
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        using var limit = new CancellationTokenSource(SetupLimit);

        while (!condition())
        {
            await Task.Delay(20, limit.Token);
        }
    }

    private sealed class TimeProviderStub : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => UtcNow;

        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
    }

    private sealed class SgsHandlerStub(
        Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> respond) : HttpMessageHandler
    {
        private int _requests;

        public int Requests => Volatile.Read(ref _requests);

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref _requests);
            return respond(request, cancellationToken);
        }
    }

    private sealed class LogCaptureStub : ILoggerProvider, ILogger
    {
        private readonly ConcurrentQueue<(LogLevel Level, string Message)> _entries = new();

        public IReadOnlyCollection<(LogLevel Level, string Message)> Entries => _entries.ToArray();

        public ILogger CreateLogger(string categoryName) => this;

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter) =>
            _entries.Enqueue((logLevel, formatter(state, exception)));

        public void Dispose()
        {
        }
    }
}
