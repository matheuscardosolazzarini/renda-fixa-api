using System.Net;
using System.Net.Http.Json;
using System.Net.Sockets;
using FixedIncome.Api.Middleware;
using FixedIncome.Application.Repositories;
using FixedIncome.Domain.Entities;
using FixedIncome.Domain.Enums;
using FixedIncome.Infrastructure;
using FixedIncome.Infrastructure.Context;
using FixedIncome.Tests.Shared;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace FixedIncome.Api.Tests;

public class ExceptionHandlingMiddlewareCancellationTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Cancelamento_pedido_pelo_cliente_da_499_sem_corpo_e_loga_so_em_information(bool taskCanceled)
    {
        // Arrange
        var exception = taskCanceled ? new TaskCanceledException() : new OperationCanceledException();
        var context = new DefaultHttpContext { RequestAborted = new CancellationToken(canceled: true) };

        // Act
        var (body, entries) = await InvokeAsync(context, exception);

        // Assert
        Assert.Equal(499, context.Response.StatusCode);
        Assert.Empty(body);
        Assert.Equal((LogLevel.Information, (Exception)exception), Assert.Single(entries));
    }

    [Fact]
    public async Task Cancelamento_depois_de_a_resposta_comecar_nao_muda_o_status_nem_escreve()
    {
        // Arrange
        var context = new DefaultHttpContext { RequestAborted = new CancellationToken(canceled: true) };
        context.Features.Set<IHttpResponseFeature>(new StartedResponseFeatureStub());

        // Act
        var (body, entries) = await InvokeAsync(context, new OperationCanceledException());

        // Assert
        Assert.Equal(200, context.Response.StatusCode);
        Assert.Empty(body);
        Assert.Equal(LogLevel.Information, Assert.Single(entries).Item1);
    }

    [Fact]
    public async Task Cancelamento_que_o_cliente_nao_pediu_continua_500_e_vai_ao_log_como_erro()
    {
        // Arrange
        var exception = new OperationCanceledException();
        var context = new DefaultHttpContext();

        // Act
        var (body, entries) = await InvokeAsync(context, exception);

        // Assert
        Assert.Equal(500, context.Response.StatusCode);
        Assert.NotEmpty(body);
        Assert.Equal((LogLevel.Error, (Exception)exception), Assert.Single(entries));
    }

    private static async Task<(byte[] Body, List<(LogLevel, Exception?)> Entries)> InvokeAsync(
        HttpContext context, Exception exception)
    {
        var logger = new LoggerStub();
        var middleware = new ExceptionHandlingMiddleware(_ => throw exception, logger);
        using var responseBody = new MemoryStream();
        context.Response.Body = responseBody;

        await middleware.InvokeAsync(context);

        return (responseBody.ToArray(), logger.Entries);
    }

    private sealed class StartedResponseFeatureStub : HttpResponseFeature
    {
        public override bool HasStarted => true;
    }

    private sealed class LoggerStub : ILogger<ExceptionHandlingMiddleware>
    {
        public List<(LogLevel, Exception?)> Entries { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter) => Entries.Add((logLevel, exception));
    }
}

[Collection("PostgreSQL")]
public class ProjectionCancellationForwardingTests(PostgreSqlFixture postgres) : ApiTestBase(postgres)
{
    // Inicializados antes do construtor base, que já monta o host com eles.
    private readonly RepositoriesStub _repositories = new();
    private readonly RequestTokenStartupFilterStub _requestToken = new();

    protected override void ConfigureTestServices(IServiceCollection services)
    {
        services.RemoveAll<IPositionRepository>();
        services.RemoveAll<IFixedIncomeAssetRepository>();
        services.RemoveAll<IHolidayRepository>();
        services.RemoveAll<IIndexRateRepository>();
        services.AddSingleton<IPositionRepository>(_repositories);
        services.AddSingleton<IFixedIncomeAssetRepository>(_repositories);
        services.AddSingleton<IHolidayRepository>(_repositories);
        services.AddSingleton<IIndexRateRepository>(_repositories);
        services.AddSingleton<IStartupFilter>(_requestToken);
    }

    [Theory]
    [InlineData("summary", "positions,assets")]
    [InlineData("asset", "asset,positionsByAsset")]
    [InlineData("position", "position,asset")]
    public async Task Rota_de_projecao_repassa_o_cancelamento_da_requisicao_ate_os_repositorios(
        string route, string ownReads)
    {
        // Arrange
        var path = route switch
        {
            "summary" => "/api/portfolio/summary",
            "asset" => $"/api/assets/{_repositories.Asset.Id}/projection",
            _ => $"/api/positions/{_repositories.Position.Id}/projection"
        };

        // Act
        var response = await Client.GetAsync(path);

        // Assert
        Assert.Equal(200, (int)response.StatusCode);
        Assert.True(_requestToken.Token.CanBeCanceled);
        Assert.All(_repositories.Calls, call => Assert.Equal((call.Read, _requestToken.Token), call));
        Assert.Equal(
            ownReads.Split(',').Concat(["holidays", "rates", "lastRate"]).Order(),
            _repositories.Calls.Select(call => call.Read).Distinct().Order());
    }

    private sealed class RequestTokenStartupFilterStub : IStartupFilter
    {
        public CancellationToken Token { get; private set; }

        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use((context, nextMiddleware) =>
            {
                Token = context.RequestAborted;
                return nextMiddleware(context);
            });
            next(app);
        };
    }

    private sealed class RepositoriesStub
        : IPositionRepository, IFixedIncomeAssetRepository, IHolidayRepository, IIndexRateRepository
    {
        public RepositoriesStub()
        {
            Asset = new FixedIncomeAsset(
                TestIdentityProvider.AccountId,
                "Título Teste", "Emissor Teste", AssetType.Cdb, IndexType.PreFixed, 10m,
                new DateOnly(2026, 1, 1), new DateOnly(2028, 1, 1));
            Position = new Position(Asset, 1_000m, new DateOnly(2026, 1, 5));
        }

        public FixedIncomeAsset Asset { get; }

        public Position Position { get; }

        public List<(string Read, CancellationToken Token)> Calls { get; } = [];

        Task<IEnumerable<Position>> IPositionRepository.GetAllAsync(Guid ownerId, CancellationToken cancellationToken) =>
            Record<IEnumerable<Position>>("positions", cancellationToken, [Position]);

        Task<Position?> IPositionRepository.GetByIdAsync(Guid ownerId, Guid id, CancellationToken cancellationToken) =>
            Record<Position?>("position", cancellationToken, Position);

        Task<IEnumerable<Position>> IPositionRepository.GetByAssetIdAsync(Guid ownerId, Guid assetId, CancellationToken cancellationToken) =>
            Record<IEnumerable<Position>>("positionsByAsset", cancellationToken, [Position]);

        Task<IEnumerable<FixedIncomeAsset>> IFixedIncomeAssetRepository.GetAllAsync(Guid ownerId, CancellationToken cancellationToken) =>
            Record<IEnumerable<FixedIncomeAsset>>("assets", cancellationToken, [Asset]);

        Task<FixedIncomeAsset?> IFixedIncomeAssetRepository.GetByIdAsync(Guid ownerId, Guid id, CancellationToken cancellationToken) =>
            Record<FixedIncomeAsset?>("asset", cancellationToken, Asset);

        Task<IEnumerable<Holiday>> IHolidayRepository.GetAllAsync(CancellationToken cancellationToken) =>
            Record<IEnumerable<Holiday>>(
                "holidays", cancellationToken, [new Holiday(new DateOnly(2026, 1, 1), "Confraternização Universal")]);

        public Task<IEnumerable<IndexRate>> GetByIndexTypeAndPeriodAsync(
            IndexType indexType, DateOnly from, DateOnly to, CancellationToken cancellationToken) =>
            Record<IEnumerable<IndexRate>>("rates", cancellationToken, []);

        // Com uma cotação de CDI, a data padrão não depende do relógio da máquina.
        public Task<DateOnly?> GetLastReferenceDateAsync(IndexType indexType, CancellationToken cancellationToken) =>
            Record<DateOnly?>(
                "lastRate", cancellationToken, indexType == IndexType.Cdi ? new DateOnly(2026, 1, 15) : null);

        public Task<IndexRate?> GetLastBeforeAsync(IndexType indexType, DateOnly date) => throw new NotSupportedException();

        public Task<int> CountAsync(Guid ownerId, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task AddAsync(Position position, FixedIncomeAsset asset) => throw new NotSupportedException();

        public Task AddAsync(FixedIncomeAsset asset) => throw new NotSupportedException();

        public Task UpdateAsync(FixedIncomeAsset asset) => throw new NotSupportedException();

        public Task DeleteAsync(FixedIncomeAsset asset) => throw new NotSupportedException();

        public Task UpsertAsync(IEnumerable<IndexRate> rates) => throw new NotSupportedException();

        private Task<T> Record<T>(string read, CancellationToken cancellationToken, T result)
        {
            Calls.Add((read, cancellationToken));
            return Task.FromResult(result);
        }
    }
}

// O cliente desiste de verdade, com a consulta presa numa trava do PostgreSQL.
[Collection("PostgreSQL")]
public class RequestCancellationDatabaseTests(PostgreSqlFixture postgres) : ApiTestBase(postgres)
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(15);

    // Inicializados antes do construtor base, que já monta o host com eles.
    private readonly LogCollectorStub _logs = new();
    private readonly ServedRequestStartupFilterStub _served = new();

    protected override void ConfigureTestSettings(IWebHostBuilder builder) =>
        builder.ConfigureLogging(logging => logging.AddProvider(_logs));

    protected override void ConfigureTestServices(IServiceCollection services) =>
        services.AddSingleton<IStartupFilter>(_served);

    [Theory]
    [InlineData("summary", "position")]
    [InlineData("asset", "index_rate")]
    [InlineData("position", "holiday")]
    public async Task Cancelar_durante_a_consulta_responde_499_sem_log_de_erro(string route, string lockedTable)
    {
        // Arrange
        var (assetId, positionId) = await CriarTituloEDepositoAsync();
        var path = route switch
        {
            "summary" => "/api/portfolio/summary",
            "asset" => $"/api/assets/{assetId}/projection",
            _ => $"/api/positions/{positionId}/projection"
        };
        await using var connection = await AbrirConexaoAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await ExecutarAsync(connection, $"LOCK TABLE {lockedTable} IN ACCESS EXCLUSIVE MODE");
        using var cancellation = new CancellationTokenSource();
        var request = Client.SendAsync(Observada(HttpMethod.Get, path), cancellation.Token);
        await EsperarConsultaPresaAsync();

        // Act
        cancellation.Cancel();
        // A trava continua: o servidor só termina se a consulta for cancelada no banco.
        var served = await _served.Completed.WaitAsync(Limit);

        // Assert
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => request);
        Assert.DoesNotContain(_logs.Entries, entry => entry.Level >= LogLevel.Error);
        Assert.Equal((499, true), served);
        Assert.Contains(_logs.Entries, entry =>
            entry.Level == LogLevel.Information && entry.Category == typeof(ExceptionHandlingMiddleware).FullName);
        Assert.Contains(_logs.Entries, entry => entry.Category.StartsWith("Microsoft.EntityFrameworkCore"));
    }

    [Fact]
    public async Task O_cadastro_de_deposito_e_gravado_mesmo_com_o_cliente_desistindo()
    {
        // Arrange: EXCLUSIVE deixa ler e segura só a gravação.
        var (assetId, _) = await CriarTituloEDepositoAsync();
        await using var connection = await AbrirConexaoAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await ExecutarAsync(connection, "LOCK TABLE position IN EXCLUSIVE MODE");
        using var cancellation = new CancellationTokenSource();
        var message = Observada(HttpMethod.Post, "/api/positions");
        message.Content = JsonContent.Create(new { assetId, investedAmount = 500, applicationDate = "2026-01-06" });
        var request = Client.SendAsync(message, cancellation.Token);
        await EsperarConsultaPresaAsync();

        // Act
        cancellation.Cancel();
        // Dá a um cancelamento indevido o tempo de chegar ao banco antes de soltar a trava.
        await Task.Delay(TimeSpan.FromMilliseconds(500));
        var finishedWhileLocked = _served.Completed.IsCompleted;
        // O TestServer só completa a tarefa do cliente quando o servidor responde: esperar por ela
        // antes de soltar a trava prenderia o teste.
        await transaction.RollbackAsync();
        var served = await _served.Completed.WaitAsync(Limit);

        // Assert
        Assert.False(finishedWhileLocked);
        Assert.Equal((201, true), served);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => request);
        Assert.DoesNotContain(_logs.Entries, entry => entry.Level >= LogLevel.Error);
        using var scope = Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<FixedIncomeDbContext>();
        Assert.Equal(2, await context.Positions.CountAsync());
    }

    private async Task<(Guid AssetId, Guid PositionId)> CriarTituloEDepositoAsync()
    {
        var assetResponse = await Client.PostAsJsonAsync("/api/assets", new
        {
            name = "CDB Banco X",
            issuer = "Banco X",
            assetType = "Cdb",
            indexType = "PreFixed",
            rate = 10,
            issueDate = "2026-01-01",
            maturityDate = "2028-01-01"
        });
        using var assetJson = await ReadJsonAsync(assetResponse);
        var assetId = assetJson.RootElement.GetProperty("data").GetProperty("id").GetGuid();

        var positionResponse = await Client.PostAsJsonAsync(
            "/api/positions", new { assetId, investedAmount = 1_000, applicationDate = "2026-01-05" });
        using var positionJson = await ReadJsonAsync(positionResponse);

        return (assetId, positionJson.RootElement.GetProperty("data").GetProperty("id").GetGuid());
    }

    private async Task<NpgsqlConnection> AbrirConexaoAsync()
    {
        using var scope = Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<FixedIncomeDbContext>();
        var connection = new NpgsqlConnection(context.Database.GetConnectionString());
        await connection.OpenAsync();
        return connection;
    }

    private static async Task ExecutarAsync(NpgsqlConnection connection, string sql)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }

    // Outra conexão: dentro de uma transação o pg_stat_activity fica congelado na primeira leitura.
    private async Task EsperarConsultaPresaAsync()
    {
        await using var connection = await AbrirConexaoAsync();
        await using var command = new NpgsqlCommand(
            "SELECT count(*) FROM pg_stat_activity WHERE datname = current_database() AND wait_event_type = 'Lock'",
            connection);
        using var timeout = new CancellationTokenSource(Limit);

        while ((long)(await command.ExecuteScalarAsync(timeout.Token))! == 0)
        {
            await Task.Delay(20, timeout.Token);
        }
    }

    private static HttpRequestMessage Observada(HttpMethod method, string path)
    {
        var message = new HttpRequestMessage(method, path);
        message.Headers.Add(ServedRequestStartupFilterStub.Header, "1");
        return message;
    }

    // O cliente cancelado não recebe resposta: o status e o fim do pedido são lidos no servidor.
    private sealed class ServedRequestStartupFilterStub : IStartupFilter
    {
        public const string Header = "X-Test-Observed";

        private readonly TaskCompletionSource<(int Status, bool Aborted)> _completed =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task<(int Status, bool Aborted)> Completed => _completed.Task;

        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use(async (context, nextMiddleware) =>
            {
                await nextMiddleware(context);

                if (context.Request.Headers.ContainsKey(Header))
                {
                    _completed.TrySetResult((context.Response.StatusCode, context.RequestAborted.IsCancellationRequested));
                }
            });
            next(app);
        };
    }

    // Aninhada para usar os mesmos dublês. O banco é um TcpListener local, que aceita a conexão e não
    // responde; parado, vira porta fechada.
    [Collection("PostgreSQL")]
    public class DatabaseConnectionTests(PostgreSqlFixture postgres) : ApiTestBase(postgres)
    {
        // Inicializados antes do construtor base, que já monta o host com eles.
        private readonly TcpListener _database = StartListener();
        private readonly LogCollectorStub _logs = new();
        private readonly ServedRequestStartupFilterStub _served = new();

        protected override void ConfigureTestSettings(IWebHostBuilder builder) =>
            builder.ConfigureLogging(logging => logging.AddProvider(_logs));

        protected override void ConfigureTestServices(IServiceCollection services)
        {
            var port = ((IPEndPoint)_database.LocalEndpoint).Port;
            // O registro de produção, e não o do ApiTestBase: a configuração de log do banco está em teste.
            services.RemoveAll<DbContextOptions<FixedIncomeDbContext>>();
            services.AddInfrastructure(
                $"Host=127.0.0.1;Port={port};Database=fixedincome;Username=fixedincome;Password=fixedincome;Timeout=300");
            services.AddSingleton<IStartupFilter>(_served);
        }

        [Theory]
        [InlineData("summary")]
        [InlineData("asset")]
        [InlineData("position")]
        public async Task Projecao_abandonada_enquanto_abre_a_conexao_nao_registra_erro_no_log(string route)
        {
            // Arrange
            var path = route switch
            {
                "summary" => "/api/portfolio/summary",
                "asset" => $"/api/assets/{Guid.NewGuid()}/projection",
                _ => $"/api/positions/{Guid.NewGuid()}/projection"
            };
            using var timeout = new CancellationTokenSource(Limit);
            using var cancellation = new CancellationTokenSource();
            var request = Client.SendAsync(Observada(HttpMethod.Get, path), cancellation.Token);
            // A API já mandou o pedido de SSL e espera a resposta: a conexão está no meio da abertura.
            using var connection = await _database.AcceptSocketAsync(timeout.Token);
            await connection.ReceiveAsync(new byte[1], timeout.Token);

            // Act
            cancellation.Cancel();
            // O Npgsql só olha o token no passo seguinte: o banco recusa o SSL e a abertura anda, já cancelada.
            await connection.SendAsync("N"u8.ToArray(), timeout.Token);
            var served = await _served.Completed.WaitAsync(Limit);
            _database.Stop();

            // Assert
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => request);
            Assert.DoesNotContain(_logs.Entries, entry => entry.Level >= LogLevel.Error);
            Assert.Equal((499, true), served);
            Assert.Contains(_logs.Entries, entry =>
                entry.Level == LogLevel.Information && entry.Category == typeof(ExceptionHandlingMiddleware).FullName);
            // Sem isto o teste passaria se o cancelamento chegasse antes da abertura.
            Assert.Contains(_logs.Entries, entry =>
                entry.Level == LogLevel.Information
                && entry.Category == "Microsoft.EntityFrameworkCore.Database.Connection");
        }

        [Fact]
        public async Task Banco_inalcancavel_responde_500_e_vai_ao_log_como_erro_com_a_excecao()
        {
            // Arrange
            _database.Stop();

            // Act
            var response = await Client.GetAsync("/api/portfolio/summary");

            // Assert
            Assert.Equal(500, (int)response.StatusCode);
            using var json = await ReadJsonAsync(response);
            Assert.False(json.RootElement.GetProperty("success").GetBoolean());
            Assert.Equal(
                "Ocorreu um erro interno. Tente novamente mais tarde.",
                json.RootElement.GetProperty("message").GetString());
            Assert.Contains(_logs.Entries, entry =>
                entry.Level == LogLevel.Error
                && entry.Category == typeof(ExceptionHandlingMiddleware).FullName
                && entry.Message.Contains("Npgsql.NpgsqlException"));
        }

        private static TcpListener StartListener()
        {
            var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            return listener;
        }
    }

    private sealed class LogCollectorStub : ILoggerProvider
    {
        private readonly object _lock = new();
        private readonly List<(LogLevel Level, string Category, string Message)> _entries = [];

        public IReadOnlyList<(LogLevel Level, string Category, string Message)> Entries
        {
            get
            {
                lock (_lock)
                {
                    return _entries.ToList();
                }
            }
        }

        public ILogger CreateLogger(string categoryName) => new CategoryLogger(this, categoryName);

        public void Dispose()
        {
        }

        private void Add(LogLevel level, string category, string message)
        {
            lock (_lock)
            {
                _entries.Add((level, category, message));
            }
        }

        private sealed class CategoryLogger(LogCollectorStub owner, string category) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(
                LogLevel logLevel, EventId eventId, TState state, Exception? exception,
                Func<TState, Exception?, string> formatter) =>
                owner.Add(logLevel, category, $"{formatter(state, exception)} {exception}");
        }
    }
}
