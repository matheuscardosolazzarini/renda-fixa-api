using System.Net;
using System.Net.Http.Json;
using System.Text;
using FixedIncome.Application.Common;
using FixedIncome.Application.Repositories;
using FixedIncome.Domain.Entities;
using FixedIncome.Domain.Enums;
using FixedIncome.Tests.Shared;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;

namespace FixedIncome.Api.Tests;

// F16, tabela A: cada mensagem de investimento e depósito, com os campos e o status.
[Collection("PostgreSQL")]
public class AssetAndDepositMessagesTests(PostgreSqlFixture postgres) : ApiTestBase(postgres)
{
    private const string NotFoundMessage = "Não encontramos este investimento.";

    private readonly LogCollector _logs = new();

    protected override void ConfigureTestSettings(IWebHostBuilder builder) =>
        builder.ConfigureLogging(logging => logging.AddProvider(_logs));

    [Theory]
    [InlineData("name", "Cdb", "PreFixed", "10", "2027-01-04", "Informe um nome com até 120 caracteres.", "name")]
    [InlineData("issuer", "Cdb", "PreFixed", "10", "2027-01-04", "Informe um banco ou emissor com até 120 caracteres.", "issuer")]
    [InlineData("", "Cdb", "PreFixed", "0", "2027-01-04", "A taxa precisa ser maior que zero.", "rate")]
    [InlineData("", "Cdb", "Cdi", "501", "2027-01-04", "A taxa pode ser no máximo 500% do CDI.", "rate")]
    [InlineData("", "Cdb", "PreFixed", "101", "2027-01-04", "A taxa pode ser no máximo 100% ao ano.", "rate")]
    [InlineData("", "Cdb", "Ipca", "101", "2027-01-04", "A taxa pode ser no máximo 100% ao ano acima da inflação (IPCA).", "rate")]
    [InlineData("", "Cdb", "PreFixed", "1.1234567", "2027-01-04", "A taxa pode ter no máximo 6 casas decimais.", "rate")]
    [InlineData("", "Cdb", "PreFixed", "10", "2025-01-02", "O vencimento precisa ser depois da emissão.", "maturityDate")]
    [InlineData("", "Xyz", "PreFixed", "10", "2027-01-04", "Escolha o tipo do investimento: CDB, LCI, LCA ou Tesouro.", "assetType")]
    [InlineData("", "Cdb", "Xyz", "10", "2027-01-04", "Escolha como o investimento rende: CDI, inflação (IPCA) ou taxa fixa.", "indexType")]
    public async Task Cadastro_invalido_devolve_o_texto_para_a_pessoa(
        string tooLong, string assetType, string indexType, string rate, string maturityDate,
        string message, string field)
    {
        // Arrange
        var name = tooLong == "name" ? new string('a', 121) : "CDB Banco X";
        var issuer = tooLong == "issuer" ? new string('a', 121) : "Banco X";
        var body = $$"""
            {"name":"{{name}}","issuer":"{{issuer}}","assetType":"{{assetType}}","indexType":"{{indexType}}",
             "rate":{{rate}},"issueDate":"2025-01-02","maturityDate":"{{maturityDate}}"}
            """;

        // Act
        var response = await Client.PostAsync("/api/assets", Json(body));

        // Assert
        await AssertErrorAsync(response, HttpStatusCode.BadRequest, message, field);
    }

    [Fact]
    public async Task Tipos_digitados_pela_pessoa_nao_vao_para_o_log()
    {
        // Act
        await Client.PostAsJsonAsync("/api/assets", Asset(assetType: "QaTipoDigitado"));
        await Client.PostAsJsonAsync("/api/assets", Asset(indexType: "QaIndiceDigitado"));

        // Assert
        Assert.DoesNotContain(_logs.Messages, m => m.Contains("Digitado"));
    }

    [Fact]
    public async Task Alterar_datas_de_investimento_com_depositos_aponta_emissao_e_vencimento()
    {
        // Arrange
        var id = await CreateAssetAsync();
        await CreatePositionAsync(id);
        var body = new { name = "CDB", issuer = "Banco X", rate = 10, issueDate = "2025-01-02", maturityDate = "2028-01-04" };

        // Act
        var response = await Client.PutAsJsonAsync($"/api/assets/{id}", body);

        // Assert
        await AssertErrorAsync(
            response, HttpStatusCode.BadRequest,
            "Este investimento tem depósitos, então a emissão e o vencimento não podem mudar.",
            "issueDate", "maturityDate");
    }

    [Fact]
    public async Task Excluir_investimento_com_depositos_e_recusado_sem_campo()
    {
        // Arrange
        var id = await CreateAssetAsync();
        await CreatePositionAsync(id);

        // Act
        var response = await Client.DeleteAsync($"/api/assets/{id}");

        // Assert
        await AssertErrorAsync(
            response, HttpStatusCode.BadRequest, "Este investimento tem depósitos e não pode ser excluído.");
    }

    [Theory]
    [InlineData("0", "O valor do depósito precisa ser maior que zero.", "investedAmount")]
    [InlineData("1e16", "O valor do depósito precisa ser menor que R$ 10.000.000.000.000.000.", "investedAmount")]
    [InlineData("10.999", "O valor do depósito pode ter no máximo 2 casas decimais.", "investedAmount")]
    public async Task Valor_de_deposito_invalido_devolve_o_texto_para_a_pessoa(
        string amount, string message, string field)
    {
        // Arrange
        var id = await CreateAssetAsync();
        var body = $$"""{"assetId":"{{id}}","investedAmount":{{amount}},"applicationDate":"2025-06-02"}""";

        // Act
        var response = await Client.PostAsync("/api/positions", Json(body));

        // Assert
        await AssertErrorAsync(response, HttpStatusCode.BadRequest, message, field);
    }

    [Fact]
    public async Task Deposito_fora_da_vida_do_investimento_cita_a_emissao_e_o_vencimento()
    {
        // Arrange
        var id = await CreateAssetAsync();

        // Act
        var response = await Client.PostAsJsonAsync(
            "/api/positions", new { assetId = id, investedAmount = 100, applicationDate = "2024-06-03" });

        // Assert
        await AssertErrorAsync(
            response, HttpStatusCode.BadRequest,
            "A data do depósito precisa estar entre a emissão (02/01/2025) e o vencimento (04/01/2027) do investimento.",
            "applicationDate");
    }

    [Fact]
    public async Task Deposito_fora_do_calendario_cita_os_limites_e_leva_a_data_ao_log()
    {
        // Arrange
        var id = await CreateAssetAsync(issueDate: "2019-01-01", maturityDate: "2055-01-04");

        // Act
        var response = await Client.PostAsJsonAsync(
            "/api/positions", new { assetId = id, investedAmount = 100, applicationDate = "2019-06-03" });

        // Assert
        await AssertErrorAsync(
            response, HttpStatusCode.BadRequest,
            "A data do depósito precisa estar entre 01/01/2020 e 31/12/2050.",
            "applicationDate");
        Assert.Contains(
            "Resposta 400: Data de aporte 2019-06-03 fora do período coberto pelo calendário (2020-01-01 a 2050-12-31).",
            _logs.Messages);
    }

    [Theory]
    [InlineData("GET", "")]
    [InlineData("PUT", "")]
    [InlineData("DELETE", "")]
    [InlineData("GET", "/projection")]
    public async Task Investimento_inexistente_na_rota_devolve_404_sem_campo(string method, string suffix)
    {
        // Arrange
        var id = Guid.NewGuid();
        using var request = new HttpRequestMessage(new HttpMethod(method), $"/api/assets/{id}{suffix}");

        if (method == "PUT")
        {
            request.Content = JsonContent.Create(
                new { name = "CDB", issuer = "Banco X", rate = 10, issueDate = "2025-01-02", maturityDate = "2027-01-04" });
        }

        // Act
        var response = await Client.SendAsync(request);

        // Assert
        await AssertErrorAsync(response, HttpStatusCode.NotFound, NotFoundMessage);
        Assert.Contains($"Resposta 404: Título com id {id} não encontrado.", _logs.Messages);
    }

    [Fact]
    public async Task Deposito_em_investimento_inexistente_devolve_404_apontando_asset_id()
    {
        // Arrange
        var id = Guid.NewGuid();

        // Act
        var response = await Client.PostAsJsonAsync(
            "/api/positions", new { assetId = id, investedAmount = 100, applicationDate = "2025-06-02" });

        // Assert
        await AssertErrorAsync(response, HttpStatusCode.NotFound, NotFoundMessage, "assetId");
        Assert.Contains($"Resposta 404: Título com id {id} não encontrado.", _logs.Messages);
    }

    private async Task<Guid> CreateAssetAsync(string issueDate = "2025-01-02", string maturityDate = "2027-01-04")
    {
        var response = await Client.PostAsJsonAsync("/api/assets", Asset(issueDate: issueDate, maturityDate: maturityDate));
        using var json = await ReadJsonAsync(response);
        return json.RootElement.GetProperty("data").GetProperty("id").GetGuid();
    }

    private async Task CreatePositionAsync(Guid assetId)
    {
        var response = await Client.PostAsJsonAsync(
            "/api/positions", new { assetId, investedAmount = 100, applicationDate = "2025-06-02" });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    private static object Asset(
        string assetType = "Cdb", string indexType = "PreFixed",
        string issueDate = "2025-01-02", string maturityDate = "2027-01-04") => new
        {
            name = "CDB Banco X",
            issuer = "Banco X",
            assetType,
            indexType,
            rate = 10,
            issueDate,
            maturityDate
        };

    private static StringContent Json(string body) => new(body, Encoding.UTF8, "application/json");

    internal static async Task AssertErrorAsync(
        HttpResponseMessage response, HttpStatusCode status, string message, params string[] fields)
    {
        Assert.Equal(status, response.StatusCode);
        using var json = await ReadJsonAsync(response);
        Assert.Equal(message, json.RootElement.GetProperty("message").GetString());
        Assert.Equal(
            fields, json.RootElement.GetProperty("fields").EnumerateArray().Select(f => f.GetString()!));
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

// A19 só acontece com escrita concorrente: o repositório dublê a provoca, e o caso de uso é o real.
[Collection("PostgreSQL")]
public class ConcurrencyMessageTests(PostgreSqlFixture postgres) : ApiTestBase(postgres)
{
    private const string Message = "Este investimento mudou enquanto você fazia a alteração. Abra-o de novo e repita.";

    protected override void ConfigureTestServices(IServiceCollection services)
    {
        services.RemoveAll<IFixedIncomeAssetRepository>();
        services.AddScoped<IFixedIncomeAssetRepository, ConflictingAssetRepositoryStub>();
    }

    [Theory]
    [InlineData("PUT")]
    [InlineData("DELETE")]
    public async Task Escrita_concorrente_devolve_409_sem_campo(string method)
    {
        // Arrange
        using var request = new HttpRequestMessage(new HttpMethod(method), $"/api/assets/{Guid.NewGuid()}");

        if (method == "PUT")
        {
            request.Content = JsonContent.Create(
                new { name = "CDB", issuer = "Banco X", rate = 10, issueDate = "2025-01-02", maturityDate = "2027-01-04" });
        }

        // Act
        var response = await Client.SendAsync(request);

        // Assert
        await AssetAndDepositMessagesTests.AssertErrorAsync(response, HttpStatusCode.Conflict, Message);
    }

    private sealed class ConflictingAssetRepositoryStub : IFixedIncomeAssetRepository
    {
        public Task<IEnumerable<FixedIncomeAsset>> GetAllAsync(Guid ownerId, CancellationToken cancellationToken = default) =>
            Task.FromResult(Enumerable.Empty<FixedIncomeAsset>());

        public Task<FixedIncomeAsset?> GetByIdAsync(Guid ownerId, Guid id, CancellationToken cancellationToken = default) =>
            Task.FromResult<FixedIncomeAsset?>(new FixedIncomeAsset(
                TestIdentityProvider.AccountId,
                "CDB", "Banco X", AssetType.Cdb, IndexType.PreFixed, 10m,
                new DateOnly(2025, 1, 2), new DateOnly(2027, 1, 4)));

        public Task AddAsync(FixedIncomeAsset asset) => throw new ConcurrencyConflictException();

        public Task UpdateAsync(FixedIncomeAsset asset) => throw new ConcurrencyConflictException();

        public Task DeleteAsync(FixedIncomeAsset asset) => throw new ConcurrencyConflictException();
    }
}
