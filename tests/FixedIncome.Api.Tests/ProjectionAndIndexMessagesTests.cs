using System.Net;
using System.Net.Http.Json;
using FixedIncome.Domain.Entities;
using FixedIncome.Domain.Enums;
using FixedIncome.Infrastructure.Context;
using FixedIncome.Tests.Shared;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace FixedIncome.Api.Tests;

// F16, tabelas B e C por HTTP, com o calendário semeado (2020 a 2050) e o detalhe no log.
[Collection("PostgreSQL")]
public class ProjectionAndIndexMessagesTests(PostgreSqlFixture postgres) : ApiTestBase(postgres)
{
    private const string Hint =
        "A importação de cotações pode estar desligada (IndexRatesImport:Enabled) ou ainda não ter rodado.";

    private readonly LogCollector _logs = new();

    protected override void ConfigureTestSettings(IWebHostBuilder builder) =>
        builder.ConfigureLogging(logging => logging.AddProvider(_logs));

    [Fact]
    public async Task Cdi_ausente_na_projecao_leva_a_data_e_a_chave_da_importacao_ao_log()
    {
        // Arrange
        var assetId = await CreateAssetAsync("Cdi", 100);
        var positionId = await CreatePositionAsync(assetId, "2026-09-14");

        // Act
        var response = await Client.GetAsync($"/api/positions/{positionId}/projection?referenceDate=2026-09-16");

        // Assert
        await AssertErrorAsync(response, HttpStatusCode.BadRequest,
            "Não temos a cotação do CDI de 14/09/2026. Escolha uma data até esse dia.");
        Assert.Contains($"Resposta 400: Cotação de CDI ausente para 2026-09-14. {Hint}", _logs.Messages);
    }

    // D-6: o resumo diz qual investimento falhou, sem o id do depósito.
    [Fact]
    public async Task Resumo_com_dois_investimentos_cita_o_nome_do_que_falhou()
    {
        // Arrange
        await CreatePositionAsync(await CreateAssetAsync("PreFixed", 10, "Tesouro que calcula"), "2026-09-14");
        var failingId = await CreatePositionAsync(
            await CreateAssetAsync("Cdi", 100, "CDB \"Banco\" sem CDI"), "2026-09-14");

        // Act
        var response = await Client.GetAsync("/api/portfolio/summary?referenceDate=2026-09-16");

        // Assert
        await AssertErrorAsync(response, HttpStatusCode.BadRequest,
            "Não foi possível calcular o investimento \"CDB \"Banco\" sem CDI\". "
            + "Não temos a cotação do CDI de 14/09/2026. Escolha uma data até esse dia.");
        Assert.Contains(
            $"Resposta 400: Depósito {failingId}: Cotação de CDI ausente para 2026-09-14. {Hint}", _logs.Messages);
    }

    [Fact]
    public async Task Data_anterior_ao_deposito_aponta_a_data_de_referencia()
    {
        // Arrange
        var positionId = await CreatePositionAsync(await CreateAssetAsync("PreFixed", 10), "2026-04-15");

        // Act
        var response = await Client.GetAsync($"/api/positions/{positionId}/projection?referenceDate=2026-04-14");

        // Assert
        await AssertErrorAsync(response, HttpStatusCode.BadRequest,
            "A data escolhida é anterior ao depósito, feito em 15/04/2026. Escolha uma data a partir desse dia.",
            "referenceDate");
    }

    // D-10: o fim é exclusivo, então 01/01/2051 ainda é aceito.
    [Theory]
    [InlineData("2051-01-01", HttpStatusCode.OK)]
    [InlineData("2051-01-02", HttpStatusCode.BadRequest)]
    public async Task Fronteira_do_calendario_na_projecao(string referenceDate, HttpStatusCode status)
    {
        // Arrange
        var positionId = await CreatePositionAsync(await CreateAssetAsync("PreFixed", 10), "2026-04-15");

        // Act
        var response = await Client.GetAsync(
            $"/api/positions/{positionId}/projection?referenceDate={referenceDate}");

        // Assert
        Assert.Equal(status, response.StatusCode);
        if (status == HttpStatusCode.BadRequest)
        {
            await AssertErrorAsync(response, status,
                "Só calculamos datas entre 01/01/2020 e 31/12/2050. Escolha outra data.", "referenceDate");
        }
    }

    [Fact]
    public async Task Deposito_inexistente_devolve_404_sem_campo_e_o_id_so_no_log()
    {
        // Arrange
        var id = Guid.NewGuid();

        // Act
        var response = await Client.GetAsync($"/api/positions/{id}/projection");

        // Assert
        await AssertErrorAsync(response, HttpStatusCode.NotFound, "Não encontramos este depósito.");
        Assert.Contains($"Resposta 404: Posição com id {id} não encontrada.", _logs.Messages);
    }

    [Theory]
    [InlineData("/api/indexes/PreFixed?from=2026-09-01&to=2026-10-01",
        "Só temos cotações do CDI e da inflação (IPCA).", "indexType")]
    [InlineData("/api/indexes/Cdi?from=2026-10-01&to=2026-09-01",
        "A data inicial não pode ser depois da data final.", "from,to")]
    [InlineData("/api/indexes/Cdi/accumulated?from=2026-09-24&to=2026-09-24",
        "No CDI, a data final precisa ser depois da data inicial.", "from,to")]
    [InlineData("/api/indexes/Cdi/monthly?from=2016-09-01&to=2026-09-02",
        "O período pode ter no máximo 10 anos. Começando em 01/09/2016, a data final vai até 01/09/2026.", "from,to")]
    [InlineData("/api/indexes/Cdi/accumulated?from=2019-12-31&to=2026-10-01",
        "Só temos o CDI a partir de janeiro de 2020.", "from")]
    [InlineData("/api/indexes/Ipca/accumulated?from=2019-12-31&to=2026-10-01",
        "Só temos a inflação (IPCA) a partir de janeiro de 2020.", "from")]
    [InlineData("/api/indexes/Cdi/accumulated?from=2026-09-01&to=2026-10-01",
        "Ainda não temos cotações do CDI. Tente de novo mais tarde.", "")]
    [InlineData("/api/indexes/Ipca/accumulated?from=2026-09-01&to=2026-10-01",
        "Ainda não temos a inflação (IPCA). Tente de novo mais tarde.", "")]
    public async Task Rotas_de_indexadores_devolvem_o_texto_para_a_pessoa(string path, string message, string fields)
    {
        // Act
        var response = await Client.GetAsync(path);

        // Assert
        await AssertErrorAsync(response, HttpStatusCode.BadRequest, message,
            fields.Split(',', StringSplitOptions.RemoveEmptyEntries));
    }

    [Theory]
    [InlineData("from=2026-09-12&to=2026-09-13", "Não há cotação do CDI em 12/09/2026. Escolha outro período.", "from,to")]
    [InlineData("from=2026-09-12&to=2026-09-14",
        "Não há cotação do CDI entre 12/09/2026 e 13/09/2026. Escolha outro período.", "from,to")]
    [InlineData("from=2026-09-11&to=2026-09-15", "Não temos a cotação do CDI de 11/09/2026. Escolha outro período.", "")]
    public async Task Acumulado_do_cdi_com_cotacao_no_banco(string query, string message, string fields)
    {
        // Arrange
        await SeedAsync(new IndexRate(IndexType.Cdi, new DateOnly(2026, 9, 14), 0.05m));

        // Act
        var response = await Client.GetAsync($"/api/indexes/Cdi/accumulated?{query}");

        // Assert
        await AssertErrorAsync(response, HttpStatusCode.BadRequest, message,
            fields.Split(',', StringSplitOptions.RemoveEmptyEntries));
    }

    [Theory]
    [InlineData("Cdi")]
    [InlineData("Ipca")]
    public async Task Variacao_mensal_sem_nenhuma_cotacao_antes_de_2020_continua_200(string indexType)
    {
        // Act
        var response = await Client.GetAsync($"/api/indexes/{indexType}/monthly?from=2019-01-01&to=2019-06-01");

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    private static Task AssertErrorAsync(
        HttpResponseMessage response, HttpStatusCode status, string message, params string[] fields) =>
        AssetAndDepositMessagesTests.AssertErrorAsync(response, status, message, fields);

    private async Task SeedAsync(params IndexRate[] rates)
    {
        using var scope = Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<FixedIncomeDbContext>();
        context.IndexRates.AddRange(rates);
        await context.SaveChangesAsync();
    }

    private async Task<Guid> CreateAssetAsync(string indexType, int rate, string name = "CDB Banco X")
    {
        var response = await Client.PostAsJsonAsync("/api/assets", new
        {
            name,
            issuer = "Banco X",
            assetType = "Cdb",
            indexType,
            rate,
            issueDate = "2025-01-02",
            maturityDate = "2055-01-04"
        });

        return await ReadIdAsync(response);
    }

    private async Task<Guid> CreatePositionAsync(Guid assetId, string applicationDate)
    {
        var response = await Client.PostAsJsonAsync(
            "/api/positions", new { assetId, investedAmount = 1000, applicationDate });

        return await ReadIdAsync(response);
    }

    private static async Task<Guid> ReadIdAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        using var json = await ReadJsonAsync(response);
        return json.RootElement.GetProperty("data").GetProperty("id").GetGuid();
    }

    private sealed class LogCollector : ILoggerProvider
    {
        private readonly object _lock = new();
        private readonly List<string> _messages = [];

        public IReadOnlyList<string> Messages
        {
            get
            {
                lock (_lock)
                {
                    return _messages.ToList();
                }
            }
        }

        public ILogger CreateLogger(string categoryName) => new CollectingLogger(this);

        public void Dispose()
        {
        }

        private sealed class CollectingLogger(LogCollector owner) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(
                LogLevel logLevel, EventId eventId, TState state, Exception? exception,
                Func<TState, Exception?, string> formatter)
            {
                lock (owner._lock)
                {
                    owner._messages.Add(formatter(state, exception));
                }
            }
        }
    }
}
