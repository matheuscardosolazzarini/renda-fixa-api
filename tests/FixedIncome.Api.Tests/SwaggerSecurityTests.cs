using System.Text.Json;
using System.Text.Json.Nodes;
using FixedIncome.Tests.Shared;
using Microsoft.Extensions.DependencyInjection;

namespace FixedIncome.Api.Tests;

// D-15: o swagger.json diz quais rotas pedem token. O botão "Authorize" vem do esquema declarado.
[Collection("PostgreSQL")]
public class SwaggerSecurityTests(PostgreSqlFixture postgres) : ApiTestBase(postgres)
{
    private const string BearerRequirement = """[{"Bearer":[]}]""";

    [Fact]
    public async Task Swagger_declara_o_esquema_bearer_sem_exigi_lo_na_raiz()
    {
        // Act
        using var json = JsonDocument.Parse(await Client.GetStringAsync("/swagger/v1/swagger.json"));

        // Assert
        Assert.False(json.RootElement.TryGetProperty("security", out _));
        var scheme = json.RootElement.GetProperty("components").GetProperty("securitySchemes").GetProperty("Bearer");
        Assert.Equal("http", scheme.GetProperty("type").GetString());
        Assert.Equal("bearer", scheme.GetProperty("scheme").GetString());
    }

    [Fact]
    public async Task Toda_rota_protegida_tem_cadeado_401_e_503_e_nenhuma_publica_tem()
    {
        // Arrange
        string[] expectedPublic =
        [
            "get /api/indexes/{indextype}",
            "get /api/indexes/{indextype}/accumulated",
            "get /api/indexes/{indextype}/monthly"
        ];

        // Act
        using var json = JsonDocument.Parse(await Client.GetStringAsync("/swagger/v1/swagger.json"));
        var operations = json.RootElement.GetProperty("paths").EnumerateObject()
            .SelectMany(path => path.Value.EnumerateObject().Select(operation =>
                (Name: $"{operation.Name} {path.Name.ToLowerInvariant()}", Operation: operation.Value)))
            .ToList();

        // Assert
        var open = operations.Where(o => !o.Operation.TryGetProperty("security", out _)).ToList();
        Assert.Equal(expectedPublic, open.Select(o => o.Name).Order(StringComparer.Ordinal));
        Assert.All(open, o =>
        {
            Assert.False(o.Operation.GetProperty("responses").TryGetProperty("401", out _), o.Name);
            Assert.False(o.Operation.GetProperty("responses").TryGetProperty("503", out _), o.Name);
        });

        var locked = operations.Except(open).ToList();
        Assert.NotEmpty(locked);
        Assert.All(locked, o =>
        {
            Assert.Equal(BearerRequirement, JsonNode.Parse(o.Operation.GetProperty("security").GetRawText())!.ToJsonString());
            var responses = o.Operation.GetProperty("responses");
            // O mesmo envelope dos outros erros da operação.
            var envelope = responses.GetProperty("429").GetProperty("content").GetRawText();
            foreach (var status in new[] { "401", "503" })
            {
                Assert.True(responses.TryGetProperty(status, out var response), $"{o.Name} sem {status}.");
                Assert.True(
                    JsonNode.DeepEquals(
                        JsonNode.Parse(envelope), JsonNode.Parse(response.GetProperty("content").GetRawText())),
                    $"{o.Name}: o {status} não usa o envelope da operação.");
            }
        });
    }
}

// Uma rota que ninguém anotou nasce com o cadeado, pela mesma regra do pipeline.
[Collection("PostgreSQL")]
public class SwaggerSecurityUnannotatedControllerTests(PostgreSqlFixture postgres) : ApiTestBase(postgres)
{
    protected override void ConfigureTestServices(IServiceCollection services) =>
        services.AddControllers().AddApplicationPart(typeof(UnannotatedProbeController).Assembly);

    [Fact]
    public async Task Rota_sem_anotacao_nenhuma_tem_cadeado_401_e_503_com_o_envelope()
    {
        // Act
        using var json = JsonDocument.Parse(await Client.GetStringAsync("/swagger/v1/swagger.json"));

        // Assert
        var operation = json.RootElement.GetProperty("paths").GetProperty("/api/sem-anotacao").GetProperty("get");
        Assert.True(operation.TryGetProperty("security", out _));
        foreach (var status in new[] { "401", "503" })
        {
            var schema = operation.GetProperty("responses").GetProperty(status)
                .GetProperty("content").GetProperty("application/json").GetProperty("schema");
            Assert.Equal("#/components/schemas/ObjectApiResponse", schema.GetProperty("$ref").GetString());
        }
    }
}
