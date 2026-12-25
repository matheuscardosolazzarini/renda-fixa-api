using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using FixedIncome.Infrastructure.Context;
using FixedIncome.Tests.Shared;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace FixedIncome.Api.Tests;

// RN-26 com duas contas: A é a do Client; B é a outra, dona do que A tenta alcançar.
[Collection("PostgreSQL")]
public class AccountIsolationTests(PostgreSqlFixture postgres) : ApiTestBase(postgres)
{
    private const string AssetWithDeposit = "assetWithDeposit";
    private const string EmptyAsset = "emptyAsset";
    private const string Deposit = "deposit";

    private const string SummaryUrl = "/api/portfolio/summary?referenceDate=2025-12-01";

    private const string ValidUpdate =
        """{"name":"Tomado","issuer":"Outro","rate":1,"issueDate":"2025-01-01","maturityDate":"2027-01-01"}""";

    private const string InvalidUpdate =
        """{"name":"Tomado","issuer":"Outro","rate":-1,"issueDate":"2025-01-01","maturityDate":"2027-01-01"}""";

    private const string ValidDeposit = """{"assetId":"{id}","investedAmount":100,"applicationDate":"2025-06-02"}""";

    private const string InvalidDeposit = """{"assetId":"{id}","investedAmount":0,"applicationDate":"2025-06-02"}""";

    private static readonly Guid AccountB = Guid.Parse("7d0c3b52-2f4e-4a57-9a43-6c1f0f7d9b21");

    // Inicializado antes do construtor base, que já monta o host com ele.
    private readonly LogCollectorStub _logs = new();

    protected override void ConfigureTestSettings(IWebHostBuilder builder) =>
        builder.ConfigureLogging(logging =>
        {
            logging.AddProvider(_logs);
            // Todos os níveis: nenhuma linha, de nenhuma categoria, pode distinguir os dois casos.
            logging.AddFilter<LogCollectorStub>(null, LogLevel.Trace);
        });

    [Theory]
    [InlineData("GET", "/api/assets/{id}", null, AssetWithDeposit)]
    [InlineData("PUT", "/api/assets/{id}", ValidUpdate, AssetWithDeposit)]
    [InlineData("PUT", "/api/assets/{id}", ValidUpdate, EmptyAsset)]
    [InlineData("PUT", "/api/assets/{id}", InvalidUpdate, EmptyAsset)]
    [InlineData("DELETE", "/api/assets/{id}", null, AssetWithDeposit)]
    [InlineData("DELETE", "/api/assets/{id}", null, EmptyAsset)]
    [InlineData("GET", "/api/assets/{id}/projection?referenceDate=2025-12-01", null, AssetWithDeposit)]
    [InlineData("GET", "/api/assets/{id}/projection", null, AssetWithDeposit)]
    [InlineData("GET", "/api/positions/{id}/projection?referenceDate=2025-12-01", null, Deposit)]
    [InlineData("GET", "/api/positions/{id}/projection?referenceDate=2024-01-01", null, Deposit)]
    [InlineData("GET", "/api/positions/{id}/projection", null, Deposit)]
    [InlineData("POST", "/api/positions", ValidDeposit, AssetWithDeposit)]
    [InlineData("POST", "/api/positions", ValidDeposit, EmptyAsset)]
    [InlineData("POST", "/api/positions", InvalidDeposit, EmptyAsset)]
    public async Task O_que_e_de_outra_conta_responde_como_o_que_nao_existe_e_nao_muda(
        string method, string path, string? body, string target)
    {
        // Arrange
        using var clientB = CreateClient(AccountB);
        var portfolioB = await CreatePortfolioAsync(clientB, 1_000);
        var otherId = portfolioB.IdOf(target);
        var missingId = Guid.NewGuid();
        var before = await SnapshotDatabaseAsync();

        // O primeiro pedido carrega as chaves e compila as consultas, e isso gera linhas que só ele tem.
        await SendAndCollectAsync(method, path, body, missingId);
        await SendAndCollectAsync(method, path, body, otherId);

        // Act
        var missing = await SendAndCollectAsync(method, path, body, missingId);
        var other = await SendAndCollectAsync(method, path, body, otherId);

        // Assert
        Assert.Equal(HttpStatusCode.NotFound, missing.Status);
        Assert.Equal(missing.Status, other.Status);
        Assert.Equal(missing.Body, other.Body);
        Assert.Equal(missing.Headers, other.Headers);
        Assert.Contains(missing.LogLines, line => line.Contains("{id} não encontrad"));
        Assert.Equal(missing.LogLines, other.LogLines);
        Assert.Equal(before, await SnapshotDatabaseAsync());
    }

    [Fact]
    public async Task Listas_e_resumo_so_trazem_a_propria_carteira()
    {
        // Arrange
        using var clientB = CreateClient(AccountB);
        var portfolioA = await CreatePortfolioAsync(Client, 100);
        var summaryOfABeforeBHadAPortfolio = await Client.GetStringAsync(SummaryUrl);
        var portfolioB = await CreatePortfolioAsync(clientB, 1_000);

        // Act
        var seenByA = await ReadViewAsync(Client);
        var seenByB = await ReadViewAsync(clientB);
        var summaryOfAAfterBRead = await Client.GetStringAsync(SummaryUrl);

        // Assert
        AssertOnlyOwnPortfolio(seenByA, portfolioA, portfolioB, 300m);
        AssertOnlyOwnPortfolio(seenByB, portfolioB, portfolioA, 3_000m);
        // Nenhum valor calculado muda porque outra conta passou a ter carteira.
        Assert.Equal(summaryOfABeforeBHadAPortfolio, summaryOfAAfterBRead);
    }

    [Fact]
    public async Task Conta_sem_carteira_ve_listas_vazias_com_as_outras_cheias()
    {
        // Arrange
        await CreatePortfolioAsync(Client, 100);
        using var clientC = CreateClient(Guid.NewGuid());

        // Act
        var assets = await clientC.GetStringAsync("/api/assets");
        var positions = await clientC.GetStringAsync("/api/positions");
        var summary = await clientC.GetStringAsync("/api/portfolio/summary?referenceDate=2025-12-01");

        // Assert
        Assert.Empty(ReadIds(assets));
        Assert.Empty(ReadIds(positions));
        using var json = JsonDocument.Parse(summary);
        var data = json.RootElement.GetProperty("data");
        Assert.Equal(0m, data.GetProperty("totalInvestedAmount").GetDecimal());
        Assert.Equal(0, data.GetProperty("positions").GetArrayLength());
    }

    [Theory]
    [InlineData("GET", "/api/assets/{id}", null, AssetWithDeposit)]
    [InlineData("PUT", "/api/assets/{id}", ValidUpdate, EmptyAsset)]
    [InlineData("DELETE", "/api/assets/{id}", null, EmptyAsset)]
    [InlineData("GET", "/api/assets/{id}/projection?referenceDate=2025-12-01", null, AssetWithDeposit)]
    [InlineData("GET", "/api/positions/{id}/projection?referenceDate=2025-12-01", null, Deposit)]
    [InlineData("POST", "/api/positions", ValidDeposit, AssetWithDeposit)]
    public async Task Dono_forjado_na_url_ou_no_corpo_nao_alcanca_o_que_e_de_outra_conta(
        string method, string path, string? body, string target)
    {
        // Arrange
        using var clientB = CreateClient(AccountB);
        var portfolioB = await CreatePortfolioAsync(clientB, 1_000);
        var forgedPath = $"{path}{(path.Contains('?') ? '&' : '?')}ownerId={AccountB}";
        var forgedBody = body is null ? null : $$"""{"ownerId":"{{AccountB}}",{{body[1..]}}""";
        var before = await SnapshotDatabaseAsync();

        // Act
        var response = await SendAndCollectAsync(method, forgedPath, forgedBody, portfolioB.IdOf(target));

        // Assert
        Assert.Equal(HttpStatusCode.NotFound, response.Status);
        Assert.Equal(before, await SnapshotDatabaseAsync());
    }

    [Fact]
    public async Task Dono_forjado_nas_listas_no_resumo_e_no_deposito_proprio_e_ignorado()
    {
        // Arrange
        using var clientB = CreateClient(AccountB);
        var portfolioA = await CreatePortfolioAsync(Client, 100);
        var portfolioB = await CreatePortfolioAsync(clientB, 1_000);

        // Act
        var deposit = await Client.PostAsJsonAsync($"/api/positions?ownerId={AccountB}", new
        {
            assetId = portfolioA.EmptyAssetId,
            investedAmount = 50,
            applicationDate = "2025-06-02",
            ownerId = AccountB
        });
        var assets = await Client.GetStringAsync($"/api/assets?ownerId={AccountB}");
        var positions = await Client.GetStringAsync($"/api/positions?ownerId={AccountB}");
        var summary = await Client.GetStringAsync(
            $"/api/portfolio/summary?referenceDate=2025-12-01&ownerId={AccountB}");

        // Assert
        Assert.Equal(HttpStatusCode.Created, deposit.StatusCode);
        using var depositJson = await ReadJsonAsync(deposit);
        var depositId = depositJson.RootElement.GetProperty("data").GetProperty("id").GetGuid();
        Assert.Equal(portfolioA.AssetIds.Order(), ReadIds(assets).Order());
        Assert.Equal(portfolioA.PositionIds.Append(depositId).Order(), ReadIds(positions).Order());
        using var summaryJson = JsonDocument.Parse(summary);
        Assert.Equal(350m, summaryJson.RootElement.GetProperty("data").GetProperty("totalInvestedAmount").GetDecimal());
        Assert.Equal(
            portfolioB.PositionIds.Order(),
            ReadIds(await clientB.GetStringAsync("/api/positions")).Order());
    }

    // Dois investimentos com um depósito cada (amount e o dobro dele) e um terceiro, sem depósitos.
    private static async Task<Portfolio> CreatePortfolioAsync(HttpClient client, int amount)
    {
        var first = await CreateAssetAsync(client, "Cdb");
        var second = await CreateAssetAsync(client, "Lci");
        var firstDeposit = await DepositAsync(client, first, amount);
        var secondDeposit = await DepositAsync(client, second, amount * 2);

        // O vazio entra por último para as listas terem também um investimento sem depósito.
        var empty = await CreateAssetAsync(client, "Cdb");

        return new Portfolio([first, second, empty], [firstDeposit, secondDeposit]);
    }

    private static Task<Guid> CreateAssetAsync(HttpClient client, string assetType) =>
        PostAsync(client, "/api/assets", new
        {
            name = "CDB Banco X",
            issuer = "Banco X",
            assetType,
            indexType = "PreFixed",
            rate = 12,
            issueDate = "2025-01-01",
            maturityDate = "2027-01-01"
        });

    private static Task<Guid> DepositAsync(HttpClient client, Guid assetId, int amount) =>
        PostAsync(client, "/api/positions", new { assetId, investedAmount = amount, applicationDate = "2025-06-02" });

    private static async Task<Guid> PostAsync(HttpClient client, string url, object body)
    {
        var response = await client.PostAsJsonAsync(url, body);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        using var json = await ReadJsonAsync(response);
        return json.RootElement.GetProperty("data").GetProperty("id").GetGuid();
    }

    private static async Task<View> ReadViewAsync(HttpClient client) => new(
        await client.GetStringAsync("/api/assets"),
        await client.GetStringAsync("/api/positions"),
        await client.GetStringAsync(SummaryUrl));

    private static void AssertOnlyOwnPortfolio(View view, Portfolio own, Portfolio foreign, decimal total)
    {
        Assert.Equal(own.AssetIds.Order(), ReadIds(view.Assets).Order());
        Assert.Equal(own.PositionIds.Order(), ReadIds(view.Positions).Order());

        foreach (var id in foreign.AssetIds.Concat(foreign.PositionIds))
        {
            Assert.DoesNotContain(id.ToString(), view.Summary);
        }

        using var json = JsonDocument.Parse(view.Summary);
        var data = json.RootElement.GetProperty("data");
        Assert.Equal(total, data.GetProperty("totalInvestedAmount").GetDecimal());
        Assert.Equal(2, data.GetProperty("positions").GetArrayLength());
    }

    private static IEnumerable<Guid> ReadIds(string content)
    {
        using var json = JsonDocument.Parse(content);
        return json.RootElement.GetProperty("data").EnumerateArray()
            .Select(item => item.GetProperty("id").GetGuid())
            .ToList();
    }

    private async Task<Exchange> SendAndCollectAsync(string method, string path, string? body, Guid id)
    {
        using var request = new HttpRequestMessage(
            new HttpMethod(method), path.Replace("{id}", id.ToString()));

        if (body is not null)
        {
            request.Content = new StringContent(body.Replace("{id}", id.ToString()), Encoding.UTF8, "application/json");
        }

        _logs.Clear();
        var response = await Client.SendAsync(request);
        var content = await response.Content.ReadAsStringAsync();
        var headers = response.Headers.Concat(response.Content.Headers)
            .Where(header => header.Key != "Date")
            .Select(header => $"{header.Key}: {string.Join(", ", header.Value)}")
            .Order()
            .ToList();
        var lines = (await _logs.ReadFinishedRequestAsync())
            .Select(line => Regex.Replace(line.Replace(id.ToString(), "{id}"), @"\d+([.,]\d+)?ms", "{t}ms"))
            .ToList();

        return new Exchange(response.StatusCode, content, headers, lines);
    }

    // Com o xmin, uma regravação com os mesmos valores também aparece.
    private async Task<List<string>> SnapshotDatabaseAsync()
    {
        using var scope = Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<FixedIncomeDbContext>();
        var assets = await context.Database
            .SqlQueryRaw<string>(
                "SELECT a.xmin::text || ' ' || row_to_json(a)::text AS \"Value\" FROM fixed_income_asset a ORDER BY a.id")
            .ToListAsync();
        var positions = await context.Database
            .SqlQueryRaw<string>(
                "SELECT p.xmin::text || ' ' || row_to_json(p)::text AS \"Value\" FROM position p ORDER BY p.id")
            .ToListAsync();

        return [.. assets, .. positions];
    }

    private sealed record Exchange(
        HttpStatusCode Status, string Body, List<string> Headers, List<string> LogLines);

    private sealed record View(string Assets, string Positions, string Summary);

    private sealed record Portfolio(Guid[] AssetIds, Guid[] PositionIds)
    {
        public Guid EmptyAssetId => AssetIds[2];

        public Guid IdOf(string target) => target switch
        {
            AssetWithDeposit => AssetIds[0],
            EmptyAsset => EmptyAssetId,
            _ => PositionIds[0]
        };
    }

    private sealed class LogCollectorStub : ILoggerProvider, ILogger
    {
        private readonly object _lock = new();
        private readonly List<string> _lines = [];

        public ILogger CreateLogger(string categoryName) => new CategoryLogger(this, categoryName);

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            lock (_lock)
            {
                _lines.Add($"{logLevel} {formatter(state, exception)} {exception?.GetType().Name}");
            }
        }

        public void Clear()
        {
            lock (_lock)
            {
                _lines.Clear();
            }
        }

        // A linha de fim do pedido pode sair depois de o cliente já ter a resposta.
        public async Task<List<string>> ReadFinishedRequestAsync()
        {
            for (var attempt = 0; attempt < 500; attempt++)
            {
                lock (_lock)
                {
                    if (_lines.Any(line => line.Contains("Request finished")))
                    {
                        return _lines.ToList();
                    }
                }

                await Task.Delay(10);
            }

            throw new TimeoutException("O fim do pedido não apareceu no log.");
        }

        public void Dispose()
        {
        }

        private sealed class CategoryLogger(LogCollectorStub owner, string category) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(
                LogLevel logLevel, EventId eventId, TState state, Exception? exception,
                Func<TState, Exception?, string> formatter) =>
                owner.Log(
                    logLevel, eventId, state, exception, (value, error) => $"{category}: {formatter(value, error)}");
        }
    }
}
