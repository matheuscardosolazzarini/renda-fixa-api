using System.Net;
using System.Text.Json;
using FixedIncome.Tests.Shared;

namespace FixedIncome.Api.Tests;

// O front gera o schema.ts a partir de /swagger/v1/swagger.json: a rota e os schemas da variação
// mensal (RN-20) precisam estar lá, e não só na resposta.
[Collection("PostgreSQL")]
public class IndexMonthlySwaggerTests(PostgreSqlFixture postgres) : ApiTestBase(postgres)
{
    [Fact]
    public async Task Swagger_descreve_a_rota_da_variacao_mensal_com_from_e_to_obrigatorios_e_os_schemas_da_resposta()
    {
        // Arrange: a API de teste no ar, sem dados cadastrados (o swagger independe deles).
        // Act
        var response = await Client.GetAsync("/swagger/v1/swagger.json");

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = await ReadJsonAsync(response);

        var operation = json.RootElement.GetProperty("paths")
            .GetProperty("/api/Indexes/{indexType}/monthly")
            .GetProperty("get");
        var parameters = operation.GetProperty("parameters").EnumerateArray().ToList();
        foreach (var name in new[] { "from", "to" })
        {
            var parameter = Assert.Single(parameters, p => p.GetProperty("name").GetString() == name);
            Assert.Equal("query", parameter.GetProperty("in").GetString());
            Assert.True(parameter.GetProperty("required").GetBoolean());
            Assert.Equal("date", parameter.GetProperty("schema").GetProperty("format").GetString());
        }

        var responses = operation.GetProperty("responses");
        Assert.True(responses.TryGetProperty("200", out _));
        Assert.True(responses.TryGetProperty("400", out _));

        var schemas = json.RootElement.GetProperty("components").GetProperty("schemas");

        var variation = schemas.GetProperty("IndexMonthlyVariationResponse").GetProperty("properties");
        Assert.Equal(
            ["indexType", "from", "to", "effectiveTo", "months"],
            variation.EnumerateObject().Select(p => p.Name).ToArray());
        // O enum sai sem "type": só o $ref para IndexType o identifica.
        Assert.Equal("IndexType", SchemaName(variation.GetProperty("indexType")));
        Assert.Equal("date", variation.GetProperty("from").GetProperty("format").GetString());
        Assert.Equal("date", variation.GetProperty("to").GetProperty("format").GetString());
        Assert.Equal("string", variation.GetProperty("effectiveTo").GetProperty("type").GetString());
        Assert.Equal("date", variation.GetProperty("effectiveTo").GetProperty("format").GetString());
        var months = variation.GetProperty("months");
        Assert.Equal("array", months.GetProperty("type").GetString());
        Assert.Equal("IndexMonthlyItemResponse", SchemaName(months.GetProperty("items")));

        var item = schemas.GetProperty("IndexMonthlyItemResponse").GetProperty("properties");
        Assert.Equal(
            ["month", "from", "effectiveTo", "variationPercentage", "isPartial"],
            item.EnumerateObject().Select(p => p.Name).ToArray());
        foreach (var name in new[] { "month", "from", "effectiveTo" })
        {
            Assert.Equal("string", item.GetProperty(name).GetProperty("type").GetString());
            Assert.Equal("date", item.GetProperty(name).GetProperty("format").GetString());
        }

        Assert.Equal("number", item.GetProperty("variationPercentage").GetProperty("type").GetString());
        Assert.Equal("double", item.GetProperty("variationPercentage").GetProperty("format").GetString());
        Assert.Equal("boolean", item.GetProperty("isPartial").GetProperty("type").GetString());
    }

    // Nome do schema referenciado, direto ($ref) ou embrulhado em allOf.
    private static string SchemaName(JsonElement schema)
    {
        if (!schema.TryGetProperty("$ref", out var reference))
        {
            reference = schema.GetProperty("allOf")[0].GetProperty("$ref");
        }

        return reference.GetString()!.Split('/').Last();
    }
}
