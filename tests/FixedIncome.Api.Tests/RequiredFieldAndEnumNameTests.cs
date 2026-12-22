using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using FixedIncome.Tests.Shared;
using static FixedIncome.Api.Tests.AssetAndDepositMessagesTests;

namespace FixedIncome.Api.Tests;

// F16, correções do QA (D-12): todo campo obrigatório ausente ou null é pedido pelo nome.
[Collection("PostgreSQL")]
public class RequiredFieldMessagesTests(PostgreSqlFixture postgres) : ApiTestBase(postgres)
{
    public static TheoryData<string, string, bool> CreationFields() => MissingAndNull(
        ("name", "Informe o nome."),
        ("issuer", "Informe o banco ou emissor."),
        ("assetType", "Informe o tipo do investimento."),
        ("indexType", "Informe como o investimento rende."),
        ("rate", "Informe a taxa."),
        ("issueDate", "Informe a data de emissão."),
        ("maturityDate", "Informe a data de vencimento."));

    [Theory]
    [MemberData(nameof(CreationFields))]
    public async Task Campo_ausente_ou_null_no_cadastro_e_pedido_e_nada_e_gravado(
        string field, string message, bool explicitNull)
    {
        // Arrange
        var body = Without(NewAsset(), field, explicitNull);

        // Act
        var response = await Client.PostAsync("/api/assets", Json(body));

        // Assert
        await AssertErrorAsync(response, HttpStatusCode.BadRequest, message, field);
        Assert.Equal(0, (await ReadDataAsync("/api/assets")).GetArrayLength());
    }

    public static TheoryData<string, string, bool> ChangeFields() => MissingAndNull(
        ("name", "Informe o nome."),
        ("issuer", "Informe o banco ou emissor."),
        ("rate", "Informe a taxa."),
        ("issueDate", "Informe a data de emissão."),
        ("maturityDate", "Informe a data de vencimento."));

    [Theory]
    [MemberData(nameof(ChangeFields))]
    public async Task Campo_ausente_ou_null_na_alteracao_e_pedido_e_nada_muda(
        string field, string message, bool explicitNull)
    {
        // Arrange
        var id = await CreateAssetAsync();
        var before = (await ReadDataAsync($"/api/assets/{id}")).GetRawText();
        var body = Without(AssetChange(), field, explicitNull);

        // Act
        var response = await Client.PutAsync($"/api/assets/{id}", Json(body));

        // Assert
        await AssertErrorAsync(response, HttpStatusCode.BadRequest, message, field);
        Assert.Equal(before, (await ReadDataAsync($"/api/assets/{id}")).GetRawText());
    }

    public static TheoryData<string, string, bool> DepositFields() => MissingAndNull(
        ("assetId", "Informe o investimento."),
        ("investedAmount", "Informe o valor do depósito."),
        ("applicationDate", "Informe a data do depósito."));

    [Theory]
    [MemberData(nameof(DepositFields))]
    public async Task Campo_ausente_ou_null_no_deposito_e_pedido_e_nada_e_gravado(
        string field, string message, bool explicitNull)
    {
        // Arrange
        var id = await CreateAssetAsync();
        var body = Without(NewPosition(id), field, explicitNull);

        // Act
        var response = await Client.PostAsync("/api/positions", Json(body));

        // Assert
        await AssertErrorAsync(response, HttpStatusCode.BadRequest, message, field);
        Assert.Equal(0, (await ReadDataAsync("/api/positions")).GetArrayLength());
    }

    [Fact]
    public async Task Cadastro_vazio_cita_os_sete_campos()
    {
        // Act
        var response = await Client.PostAsync("/api/assets", Json("{}"));

        // Assert
        await AssertErrorAsync(
            response, HttpStatusCode.BadRequest,
            "Informe o nome. Informe o banco ou emissor. Informe o tipo do investimento. "
            + "Informe como o investimento rende. Informe a taxa. Informe a data de emissão. "
            + "Informe a data de vencimento.",
            "name", "issuer", "assetType", "indexType", "rate", "issueDate", "maturityDate");
    }

    [Fact]
    public async Task Alteracao_vazia_cita_os_cinco_campos_antes_de_buscar_o_investimento()
    {
        // Act
        var response = await Client.PutAsync($"/api/assets/{Guid.NewGuid()}", Json("{}"));

        // Assert
        await AssertErrorAsync(
            response, HttpStatusCode.BadRequest,
            "Informe o nome. Informe o banco ou emissor. Informe a taxa. Informe a data de emissão. "
            + "Informe a data de vencimento.",
            "name", "issuer", "rate", "issueDate", "maturityDate");
    }

    [Fact]
    public async Task Deposito_vazio_cita_os_tres_campos()
    {
        // Act
        var response = await Client.PostAsync("/api/positions", Json("{}"));

        // Assert
        await AssertErrorAsync(
            response, HttpStatusCode.BadRequest,
            "Informe o investimento. Informe o valor do depósito. Informe a data do depósito.",
            "assetId", "investedAmount", "applicationDate");
    }

    [Fact]
    public async Task Deposito_incompleto_em_investimento_inexistente_e_400_e_nao_404()
    {
        // Act
        var response = await Client.PostAsJsonAsync(
            "/api/positions", new { assetId = Guid.NewGuid(), applicationDate = "2025-06-02" });

        // Assert
        await AssertErrorAsync(
            response, HttpStatusCode.BadRequest, "Informe o valor do depósito.", "investedAmount");
    }

    // Cada campo, uma vez ausente e outra com null.
    private static TheoryData<string, string, bool> MissingAndNull(params (string Field, string Message)[] fields)
    {
        var cases = new TheoryData<string, string, bool>();
        foreach (var (field, message) in fields)
        {
            cases.Add(field, message, false);
            cases.Add(field, message, true);
        }

        return cases;
    }

    private static string Without(JsonObject complete, string field, bool explicitNull)
    {
        if (explicitNull)
        {
            complete[field] = null;
        }
        else
        {
            complete.Remove(field);
        }

        return complete.ToJsonString();
    }

    private static JsonObject NewAsset() => new()
    {
        ["name"] = "CDB Banco X",
        ["issuer"] = "Banco X",
        ["assetType"] = "Cdb",
        ["indexType"] = "PreFixed",
        ["rate"] = 10,
        ["issueDate"] = "2025-01-02",
        ["maturityDate"] = "2027-01-04"
    };

    private static JsonObject AssetChange() => new()
    {
        ["name"] = "CDB Banco Y",
        ["issuer"] = "Banco Y",
        ["rate"] = 11,
        ["issueDate"] = "2025-01-02",
        ["maturityDate"] = "2028-01-04"
    };

    private static JsonObject NewPosition(Guid assetId) => new()
    {
        ["assetId"] = assetId.ToString(),
        ["investedAmount"] = 100,
        ["applicationDate"] = "2025-06-02"
    };

    private async Task<Guid> CreateAssetAsync()
    {
        var response = await Client.PostAsync("/api/assets", Json(NewAsset().ToJsonString()));
        using var json = await ReadJsonAsync(response);
        return json.RootElement.GetProperty("data").GetProperty("id").GetGuid();
    }

    private async Task<JsonElement> ReadDataAsync(string url)
    {
        using var json = await ReadJsonAsync(await Client.GetAsync(url));
        return json.RootElement.GetProperty("data").Clone();
    }

    private static StringContent Json(string body) => new(body, Encoding.UTF8, "application/json");
}

// F16, correções do QA (D-13): o corpo aceita um nome de enum por vez.
[Collection("PostgreSQL")]
public class EnumNameMessagesTests(PostgreSqlFixture postgres) : ApiTestBase(postgres)
{
    private const string ChooseAssetType = "Escolha o tipo do investimento: CDB, LCI, LCA ou Tesouro.";
    private const string ChooseIndexType = "Escolha como o investimento rende: CDI, inflação (IPCA) ou taxa fixa.";

    [Theory]
    [InlineData("assetType", "\"Lci,Lca\"", ChooseAssetType)]
    [InlineData("assetType", "\"Cdb,Cdb\"", ChooseAssetType)]
    [InlineData("assetType", "\"1\"", ChooseAssetType)]
    [InlineData("assetType", "\"+1\"", ChooseAssetType)]
    [InlineData("assetType", "1", "Confira o tipo do investimento: o valor enviado não é válido.")]
    [InlineData("indexType", "\"Cdi,Ipca\"", ChooseIndexType)]
    [InlineData("indexType", "\"Cdi,Cdi\"", ChooseIndexType)]
    [InlineData("indexType", "\"1\"", ChooseIndexType)]
    [InlineData("indexType", "\"+1\"", ChooseIndexType)]
    [InlineData("indexType", "1", "Confira como o investimento rende: o valor enviado não é válido.")]
    public async Task Lista_ou_numero_no_lugar_do_nome_e_recusado(string field, string value, string message)
    {
        // Arrange
        var assetType = field == "assetType" ? value : "\"Cdb\"";
        var indexType = field == "indexType" ? value : "\"PreFixed\"";

        // Act
        var response = await Client.PostAsync("/api/assets", Asset(assetType, indexType));

        // Assert
        await AssertErrorAsync(response, HttpStatusCode.BadRequest, message, field);
    }

    [Theory]
    [InlineData("Cdb", "PreFixed", "Cdb", "PreFixed")]
    [InlineData("CDB", "PREFIXED", "Cdb", "PreFixed")]
    [InlineData("lci", "cdi", "Lci", "Cdi")]
    [InlineData("LCI", "CDI", "Lci", "Cdi")]
    [InlineData("lca", "ipca", "Lca", "Ipca")]
    [InlineData("LCA", "IPCA", "Lca", "Ipca")]
    [InlineData("treasurybond", "prefixed", "TreasuryBond", "PreFixed")]
    [InlineData("TREASURYBOND", "PreFixed", "TreasuryBond", "PreFixed")]
    [InlineData(" Cdb ", " Cdi ", "Cdb", "Cdi")]
    public async Task Nome_valido_em_qualquer_caixa_e_aceito(
        string assetType, string indexType, string savedAssetType, string savedIndexType)
    {
        // Act
        var response = await Client.PostAsync("/api/assets", Asset($"\"{assetType}\"", $"\"{indexType}\""));

        // Assert
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        using var json = await ReadJsonAsync(response);
        var data = json.RootElement.GetProperty("data");
        Assert.Equal(savedAssetType, data.GetProperty("assetType").GetString());
        Assert.Equal(savedIndexType, data.GetProperty("indexType").GetString());
    }

    private static StringContent Asset(string assetType, string indexType) => new(
        $$"""
        {"name":"CDB","issuer":"Banco X","assetType":{{assetType}},"indexType":{{indexType}},
         "rate":10,"issueDate":"2025-01-02","maturityDate":"2027-01-04"}
        """,
        Encoding.UTF8, "application/json");
}
