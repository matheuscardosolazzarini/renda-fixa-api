using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using FixedIncome.Tests.Shared;

namespace FixedIncome.Api.Tests;

[Collection("PostgreSQL")]
public class BodyCharsetTests(PostgreSqlFixture postgres) : ApiTestBase(postgres)
{
    private const string Asset =
        """{"name":"CDB Açaí","issuer":"Banco X","assetType":"Cdb","indexType":"PreFixed","rate":10,"issueDate":"2025-01-02","maturityDate":"2027-01-04"}""";

    [Theory]
    [InlineData("POST", "/api/assets")]
    [InlineData("PUT", "/api/assets/00000000-0000-0000-0000-000000000001")]
    [InlineData("POST", "/api/positions")]
    public async Task Bytes_invalidos_para_o_utf16_declarado_dao_400(string method, string route)
    {
        // Arrange: 3 bytes, número ímpar, que o UTF-16 não consegue ler.
        using var request = CreateRequest(new HttpMethod(method), route, "{ }"u8.ToArray());

        // Act
        var response = await Client.SendAsync(request);

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(
            """{"statusCode":400,"success":false,"message":"Não conseguimos ler os dados enviados. Confira e tente de novo.","data":null,"fields":[]}""",
            await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Utf16_valido_continua_aceito_nas_tres_rotas_de_escrita()
    {
        // Arrange
        using var createAsset = CreateRequest(HttpMethod.Post, "/api/assets", Encoding.Unicode.GetBytes(Asset));

        // Act
        var assetResponse = await Client.SendAsync(createAsset);
        using var assetJson = await ReadJsonAsync(assetResponse);
        var assetId = assetJson.RootElement.GetProperty("data").GetProperty("id").GetGuid();

        using var updateAsset = CreateRequest(HttpMethod.Put, $"/api/assets/{assetId}", Encoding.Unicode.GetBytes(Asset));
        var updateResponse = await Client.SendAsync(updateAsset);

        var position = JsonSerializer.Serialize(new { assetId, investedAmount = 1000, applicationDate = "2025-01-02" });
        using var createPosition = CreateRequest(HttpMethod.Post, "/api/positions", Encoding.Unicode.GetBytes(position));
        var positionResponse = await Client.SendAsync(createPosition);

        // Assert
        Assert.Equal(HttpStatusCode.Created, assetResponse.StatusCode);
        Assert.Equal("CDB Açaí", assetJson.RootElement.GetProperty("data").GetProperty("name").GetString());
        Assert.Equal(HttpStatusCode.OK, updateResponse.StatusCode);
        Assert.Equal(HttpStatusCode.Created, positionResponse.StatusCode);
    }

    private static HttpRequestMessage CreateRequest(HttpMethod method, string route, byte[] body)
    {
        var content = new ByteArrayContent(body);
        content.Headers.ContentType = new MediaTypeHeaderValue("application/json") { CharSet = "utf-16" };
        return new HttpRequestMessage(method, route) { Content = content };
    }
}
