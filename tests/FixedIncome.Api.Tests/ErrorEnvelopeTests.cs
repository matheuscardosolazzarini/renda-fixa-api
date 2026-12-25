using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FixedIncome.Application.Common;
using FixedIncome.Application.DTOs;
using FixedIncome.Application.UseCases;
using FixedIncome.Domain.Common;
using FixedIncome.Tests.Shared;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;

namespace FixedIncome.Api.Tests;

// F16, D-2 e D-3: o campo fields do envelope e o detalhe técnico, que vai só para o log.
[Collection("PostgreSQL")]
public class ErrorEnvelopeFieldsTests(PostgreSqlFixture postgres) : ApiTestBase(postgres)
{
    [Fact]
    public async Task Sucesso_criacao_e_erro_sem_campo_devolvem_fields_vazia_no_json()
    {
        // Act
        var ok = await Client.GetAsync("/api/assets");
        var created = await Client.PostAsJsonAsync("/api/assets", Asset());
        var notFound = await Client.GetAsync($"/api/assets/{Guid.NewGuid()}");

        // Assert
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, notFound.StatusCode);
        foreach (var response in new[] { ok, created, notFound })
        {
            Assert.Empty(await ReadFieldsAsync(response));
        }
    }

    [Theory]
    [InlineData("Xyz", "PreFixed", "assetType")]
    [InlineData("Cdb", "Xyz", "indexType")]
    public async Task Tipo_invalido_no_cadastro_aponta_o_campo(string assetType, string indexType, string expected)
    {
        // Act
        var response = await Client.PostAsJsonAsync("/api/assets", Asset(assetType, indexType));

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal([expected], await ReadFieldsAsync(response));
    }

    [Fact]
    public async Task Vencimento_antes_da_emissao_aponta_so_o_vencimento()
    {
        // Act
        var response = await Client.PostAsJsonAsync("/api/assets", Asset(maturityDate: "2024-01-01"));

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(["maturityDate"], await ReadFieldsAsync(response));
    }

    [Fact]
    public async Task Deposito_em_investimento_inexistente_aponta_asset_id()
    {
        // Act
        var response = await Client.PostAsJsonAsync(
            "/api/positions",
            new { assetId = Guid.NewGuid(), investedAmount = 100, applicationDate = "2025-06-02" });

        // Assert
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal(["assetId"], await ReadFieldsAsync(response));
    }

    [Fact]
    public async Task Data_de_referencia_anterior_ao_deposito_aponta_reference_date()
    {
        // Arrange
        var positionId = await CreatePositionAsync("2025-06-02");

        // Act
        var response = await Client.GetAsync($"/api/positions/{positionId}/projection?referenceDate=2025-05-30");

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(["referenceDate"], await ReadFieldsAsync(response));
    }

    [Fact]
    public async Task Data_de_referencia_padrao_anterior_ao_deposito_aponta_reference_date()
    {
        // Arrange: sem cotação, a data padrão é hoje, anterior a um depósito em 2049.
        var positionId = await CreatePositionAsync("2049-06-01");

        // Act
        var response = await Client.GetAsync($"/api/positions/{positionId}/projection");

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(["referenceDate"], await ReadFieldsAsync(response));
    }

    [Theory]
    [InlineData("/api/indexes/PreFixed?from=2025-01-01&to=2025-02-01", "indexType")]
    [InlineData("/api/indexes/PreFixed/accumulated?from=2025-01-01&to=2025-02-01", "indexType")]
    [InlineData("/api/indexes/PreFixed/monthly?from=2025-01-01&to=2025-02-01", "indexType")]
    [InlineData("/api/indexes/Cdi?from=2025-02-01&to=2025-01-01", "from,to")]
    [InlineData("/api/indexes/Cdi/accumulated?from=2025-02-01&to=2025-01-01", "from,to")]
    [InlineData("/api/indexes/Cdi/monthly?from=2025-02-01&to=2025-01-01", "from,to")]
    public async Task Erro_de_indexador_ou_de_periodo_aponta_os_parametros(string path, string expected)
    {
        // Act
        var response = await Client.GetAsync(path);

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(expected.Split(','), await ReadFieldsAsync(response));
    }

    [Fact]
    public async Task Swagger_descreve_todo_envelope_com_os_cinco_campos_e_fields_como_lista_de_texto()
    {
        // Act
        var response = await Client.GetAsync("/swagger/v1/swagger.json");
        var content = await response.Content.ReadAsStringAsync();

        // Assert
        using var json = JsonDocument.Parse(content);
        var envelopes = json.RootElement.GetProperty("components").GetProperty("schemas").EnumerateObject()
            .Where(s => s.Value.TryGetProperty("properties", out var p) && p.TryGetProperty("statusCode", out _))
            .ToList();
        Assert.NotEmpty(envelopes);
        Assert.All(envelopes, schema =>
        {
            var properties = schema.Value.GetProperty("properties");
            Assert.Equal(
                ["statusCode", "success", "message", "data", "fields"],
                properties.EnumerateObject().Select(p => p.Name));
            var fields = properties.GetProperty("fields");
            Assert.Equal("array", fields.GetProperty("type").GetString());
            Assert.Equal("string", fields.GetProperty("items").GetProperty("type").GetString());
            Assert.True(fields.GetProperty("nullable").GetBoolean());
        });
        Assert.DoesNotContain("logDetail", content, StringComparison.OrdinalIgnoreCase);
    }

    private async Task<Guid> CreatePositionAsync(string applicationDate)
    {
        var asset = await Client.PostAsJsonAsync("/api/assets", Asset(maturityDate: "2050-01-03"));
        using var assetJson = await ReadJsonAsync(asset);
        var assetId = assetJson.RootElement.GetProperty("data").GetProperty("id").GetGuid();

        var position = await Client.PostAsJsonAsync(
            "/api/positions", new { assetId, investedAmount = 100, applicationDate });
        using var positionJson = await ReadJsonAsync(position);
        return positionJson.RootElement.GetProperty("data").GetProperty("id").GetGuid();
    }

    private static object Asset(
        string assetType = "Cdb", string indexType = "PreFixed", string maturityDate = "2027-01-04") => new
        {
            name = "CDB Banco X",
            issuer = "Banco X",
            assetType,
            indexType,
            rate = 10,
            issueDate = "2025-01-02",
            maturityDate
        };

    private static async Task<string?[]> ReadFieldsAsync(HttpResponseMessage response)
    {
        using var json = await ReadJsonAsync(response);
        return json.RootElement.GetProperty("fields").EnumerateArray().Select(f => f.GetString()).ToArray();
    }
}

[Collection("PostgreSQL")]
public class ErrorDetailLoggingTests(PostgreSqlFixture postgres) : ApiTestBase(postgres)
{
    private const string Detail = "Depósito 42 sem cotação em 2026-01-02.";

    private readonly LogCollector _logs = new();

    protected override void ConfigureTestSettings(IWebHostBuilder builder) =>
        builder.ConfigureLogging(logging => logging.AddProvider(_logs));

    protected override void ConfigureTestServices(IServiceCollection services)
    {
        services.RemoveAll<IGetAllAssetsUseCase>();
        services.AddScoped<IGetAllAssetsUseCase, DetailedErrorUseCaseStub>();
        services.RemoveAll<IGetAssetByIdUseCase>();
        services.AddScoped<IGetAssetByIdUseCase, EscapingExceptionUseCaseStub>();
    }

    [Fact]
    public async Task Resposta_com_detalhe_o_registra_em_information_e_nao_o_envia_no_json()
    {
        // Act
        var response = await Client.GetAsync("/api/assets");
        var content = await response.Content.ReadAsStringAsync();

        // Assert
        Assert.Contains(_logs.Entries, e => e == (LogLevel.Information, $"Resposta 400: {Detail}"));
        Assert.DoesNotContain("logDetail", content, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("42", content);
    }

    [Fact]
    public async Task Resposta_sem_detalhe_nao_registra_nada_do_filtro()
    {
        // Act
        await Client.GetAsync("/api/positions");

        // Assert
        Assert.DoesNotContain(_logs.Entries, e => e.Message.StartsWith("Resposta ", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Excecao_que_escapa_sai_com_fields_pelo_middleware_e_o_log_mostra_o_detalhe()
    {
        // Act
        var response = await Client.GetAsync($"/api/assets/{Guid.NewGuid()}");

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var json = await ReadJsonAsync(response);
        Assert.Equal(
            ["rate"], json.RootElement.GetProperty("fields").EnumerateArray().Select(f => f.GetString()));
        Assert.Contains(_logs.Exceptions, text => text.Contains(Detail));
    }

    private sealed class DetailedErrorUseCaseStub : IGetAllAssetsUseCase
    {
        public Task<ApiResponse<IEnumerable<AssetResponse>>> ExecuteAsync(Guid ownerId) =>
            Task.FromResult(ApiResponse<IEnumerable<AssetResponse>>.BadRequest("Mensagem.", Detail));
    }

    private sealed class EscapingExceptionUseCaseStub : IGetAssetByIdUseCase
    {
        public Task<ApiResponse<AssetResponse>> ExecuteAsync(Guid ownerId, Guid id) =>
            throw new DomainException("Mensagem.", Detail, ["rate"]);
    }

    private sealed class LogCollector : ILoggerProvider
    {
        private readonly object _lock = new();
        private readonly List<(LogLevel Level, string Message)> _entries = [];
        private readonly List<string> _exceptions = [];

        public IReadOnlyList<(LogLevel Level, string Message)> Entries
        {
            get
            {
                lock (_lock)
                {
                    return _entries.ToList();
                }
            }
        }

        public IReadOnlyList<string> Exceptions
        {
            get
            {
                lock (_lock)
                {
                    return _exceptions.ToList();
                }
            }
        }

        public ILogger CreateLogger(string categoryName) => new CollectingLogger(this);

        public void Dispose()
        {
        }

        private void Add(LogLevel level, string message, Exception? exception)
        {
            lock (_lock)
            {
                _entries.Add((level, message));

                if (exception is not null)
                {
                    _exceptions.Add(exception.ToString());
                }
            }
        }

        private sealed class CollectingLogger(LogCollector owner) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(
                LogLevel logLevel, EventId eventId, TState state, Exception? exception,
                Func<TState, Exception?, string> formatter) =>
                owner.Add(logLevel, formatter(state, exception), exception);
        }
    }
}
