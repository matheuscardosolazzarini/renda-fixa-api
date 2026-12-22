using System.Net;
using System.Net.Http.Json;
using System.Text;
using FixedIncome.Api.Errors;
using FixedIncome.Application.Common;
using FixedIncome.Tests.Shared;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Routing;
using static FixedIncome.Api.Tests.AssetAndDepositMessagesTests;

namespace FixedIncome.Api.Tests;

// F16, tabela D: a fábrica de model binding e o texto por status, sem subir a aplicação.
public class InvalidModelStateTextTests
{
    private const string UnreadableBody = "Não conseguimos ler os dados enviados. Confira e tente de novo.";

    [Theory]
    [InlineData("name", "o nome")]
    [InlineData("issuer", "o banco ou emissor")]
    [InlineData("assetType", "o tipo do investimento")]
    [InlineData("indexType", "como o investimento rende")]
    [InlineData("rate", "a taxa")]
    [InlineData("issueDate", "a data de emissão")]
    [InlineData("maturityDate", "a data de vencimento")]
    [InlineData("assetId", "o investimento")]
    [InlineData("investedAmount", "o valor do depósito")]
    [InlineData("applicationDate", "a data do depósito")]
    [InlineData("referenceDate", "a data")]
    [InlineData("from", "a data inicial")]
    [InlineData("to", "a data final")]
    [InlineData("id", "o código")]
    public void Cada_campo_tem_o_seu_rotulo_nos_textos_de_obrigatorio_e_de_invalido(string field, string label)
    {
        // Act
        var required = Respond((field, $"The {field} field is required."));
        var invalid = Respond((field, "The value is not valid."));

        // Assert
        Assert.Equal($"Informe {label}.", required.Message);
        Assert.Equal([field], required.Fields);
        Assert.Equal($"Confira {label}: o valor enviado não é válido.", invalid.Message);
        Assert.Equal([field], invalid.Fields);
    }

    [Theory]
    [InlineData("MaturityDate")]
    [InlineData("maturityDate")]
    [InlineData("$.maturityDate")]
    [InlineData("$.MaturityDate")]
    public void Chave_em_qualquer_forma_da_o_mesmo_nome_de_campo(string key)
    {
        // Act
        var response = Respond((key, "The value is not valid."));

        // Assert
        Assert.Equal(["maturityDate"], response.Fields);
    }

    [Theory]
    [InlineData("desconhecido")]
    [InlineData("$.rate.value")]
    [InlineData("$")]
    [InlineData("request")]
    [InlineData("")]
    public void Chave_que_nao_e_campo_conhecido_vira_o_texto_do_corpo_inteiro(string key)
    {
        // Act
        var response = Respond((key, "The value is not valid."));

        // Assert
        Assert.Equal(UnreadableBody, response.Message);
        Assert.Empty(response.Fields);
    }

    [Fact]
    public void Erro_de_campo_vence_o_do_corpo_e_o_campo_nao_se_repete()
    {
        // Act
        var response = Respond(
            ("request", "The request field is required."),
            ("$.rate", "The value is not valid."),
            ("Rate", "The value is not valid."));

        // Assert
        Assert.Equal("Confira a taxa: o valor enviado não é válido.", response.Message);
        Assert.Equal(["rate"], response.Fields);
    }

    [Fact]
    public void Campos_do_corpo_saem_na_ordem_dos_rotulos_e_nao_na_do_model_state()
    {
        // Act: o ModelState enumera a chave mais curta primeiro, então a taxa viria antes do emissor.
        var response = Respond(
            ("Rate", "The value is not valid."),
            ("Issuer", "The Issuer field is required."));

        // Assert
        Assert.Equal("Informe o banco ou emissor. Confira a taxa: o valor enviado não é válido.", response.Message);
        Assert.Equal(["issuer", "rate"], response.Fields);
    }

    [Theory]
    [InlineData(404, "Não encontramos o que você procura.")]
    [InlineData(405, "Esta operação não está disponível.")]
    [InlineData(415, "Não reconhecemos o formato dos dados enviados.")]
    [InlineData(418, "Não foi possível concluir o pedido.")]
    public void Status_sem_corpo_tem_texto_para_a_pessoa(int statusCode, string expected)
    {
        // Act
        var message = StatusCodeMessage.For(statusCode);

        // Assert
        Assert.Equal(expected, message);
    }

    private static ApiResponse<object> Respond(params (string Key, string Error)[] errors)
    {
        var context = new ActionContext(new DefaultHttpContext(), new RouteData(), new ActionDescriptor());

        foreach (var (key, error) in errors)
        {
            context.ModelState.AddModelError(key, error);
        }

        var result = Assert.IsType<ObjectResult>(InvalidModelStateResponse.Create(context));
        return Assert.IsType<ApiResponse<object>>(result.Value);
    }
}

// F16, tabela D e C2: os mesmos textos pelo HTTP.
[Collection("PostgreSQL")]
public class FrameworkAndBindingMessagesTests(PostgreSqlFixture postgres) : ApiTestBase(postgres)
{
    private const string OnlyCdiAndIpca = "Só temos cotações do CDI e da inflação (IPCA).";
    private const string Period = "from=2026-01-02&to=2026-02-02";

    [Theory]
    [InlineData("""{"issuer":"Banco X","assetType":"Cdb","indexType":"PreFixed","rate":10,"issueDate":"2025-01-02","maturityDate":"2027-01-04"}""",
        "Informe o nome.", "name")]
    [InlineData("""{"name":"CDB","issuer":"Banco X","assetType":"Cdb","rate":10,"issueDate":"2025-01-02","maturityDate":"2027-01-04"}""",
        "Informe como o investimento rende.", "indexType")]
    [InlineData("""{"name":"CDB","issuer":"Banco X","assetType":"Cdb","indexType":5,"rate":10}""",
        "Confira como o investimento rende: o valor enviado não é válido.", "indexType")]
    [InlineData("""{"name":"CDB","rate":"abc"}""", "Confira a taxa: o valor enviado não é válido.", "rate")]
    public async Task Campo_do_corpo_ausente_ou_invalido_e_apontado(string body, string message, string field)
    {
        // Arrange
        using var content = new StringContent(body, Encoding.UTF8, "application/json");

        // Act
        var response = await Client.PostAsync("/api/assets", content);

        // Assert
        await AssertErrorAsync(response, HttpStatusCode.BadRequest, message, field);
    }

    [Fact]
    public async Task Dois_campos_errados_no_mesmo_pedido_unem_as_frases_e_os_campos()
    {
        // Act
        var response = await Client.GetAsync("/api/indexes/Cdi");

        // Assert
        await AssertErrorAsync(
            response, HttpStatusCode.BadRequest, "Informe a data inicial. Informe a data final.", "from", "to");
    }

    [Theory]
    [InlineData("/api/indexes/abc?" + Period)]
    [InlineData("/api/indexes/abc/accumulated?" + Period)]
    [InlineData("/api/indexes/abc/monthly?" + Period)]
    [InlineData("/api/indexes/7?" + Period)]
    [InlineData("/api/indexes/7/accumulated?" + Period)]
    [InlineData("/api/indexes/7/monthly?" + Period)]
    public async Task Indexador_invalido_na_rota_usa_o_texto_de_cdi_e_ipca(string url)
    {
        // Act
        var response = await Client.GetAsync(url);

        // Assert
        await AssertErrorAsync(response, HttpStatusCode.BadRequest, OnlyCdiAndIpca, "indexType");
    }

    [Theory]
    [InlineData("/api/assets/nao-e-um-guid", "Confira o código: o valor enviado não é válido.", "id")]
    [InlineData("/api/positions/3fa85f64-5717-4562-b3fc-2c963f66afa6/projection?referenceDate=31/12/2026",
        "Confira a data: o valor enviado não é válido.", "referenceDate")]
    public async Task Parametro_invalido_de_rota_ou_de_query_e_apontado(string url, string message, string field)
    {
        // Act
        var response = await Client.GetAsync(url);

        // Assert
        await AssertErrorAsync(response, HttpStatusCode.BadRequest, message, field);
    }

    [Theory]
    [InlineData("maturitydate")]
    [InlineData("MATURITYDATE")]
    public async Task Campo_do_corpo_e_reconhecido_sem_diferenciar_maiusculas(string name)
    {
        // Arrange
        using var content = new StringContent($"{{\"{name}\":\"abc\"}}", Encoding.UTF8, "application/json");

        // Act
        var response = await Client.PostAsync("/api/assets", content);

        // Assert
        await AssertErrorAsync(
            response, HttpStatusCode.BadRequest,
            "Confira a data de vencimento: o valor enviado não é válido.", "maturityDate");
    }

    [Fact]
    public async Task Valor_digitado_com_is_required_nao_vira_campo_que_faltou()
    {
        // Act
        var response = await Client.GetAsync(
            "/api/positions/3fa85f64-5717-4562-b3fc-2c963f66afa6/projection?referenceDate=is%20required");

        // Assert
        await AssertErrorAsync(
            response, HttpStatusCode.BadRequest,
            "Confira a data: o valor enviado não é válido.", "referenceDate");
    }

    [Theory]
    [InlineData("{name:\"CDB\"}")]
    [InlineData("")]
    public async Task Corpo_ilegivel_nao_aponta_campo(string body)
    {
        // Arrange
        using var content = new StringContent(body, Encoding.UTF8, "application/json");

        // Act
        var response = await Client.PostAsync("/api/assets", content);

        // Assert
        await AssertErrorAsync(
            response, HttpStatusCode.BadRequest,
            "Não conseguimos ler os dados enviados. Confira e tente de novo.");
    }

    [Theory]
    [InlineData("GET", "/api/foo", 404, "Não encontramos o que você procura.")]
    [InlineData("PATCH", "/api/assets", 405, "Esta operação não está disponível.")]
    [InlineData("POST", "/api/assets", 415, "Não reconhecemos o formato dos dados enviados.")]
    public async Task Erro_do_framework_sai_com_texto_para_a_pessoa(
        string method, string url, int status, string message)
    {
        // Arrange
        using var request = new HttpRequestMessage(new HttpMethod(method), url)
        {
            Content = method == "GET" ? null : new StringContent("name=CDB", Encoding.UTF8, "text/plain")
        };

        // Act
        var response = await Client.SendAsync(request);

        // Assert
        await AssertErrorAsync(response, (HttpStatusCode)status, message);
    }

    [Fact]
    public async Task Excesso_de_escritas_pede_para_esperar_um_minuto()
    {
        // Arrange
        for (var index = 0; index < 30; index++)
        {
            await Client.PostAsJsonAsync("/api/assets", WriteRateLimitTestRequests.CreateAssetRequest());
        }

        // Act
        var response = await Client.PostAsJsonAsync("/api/assets", WriteRateLimitTestRequests.CreateAssetRequest());

        // Assert
        await AssertErrorAsync(
            response, HttpStatusCode.TooManyRequests,
            "Foram muitas alterações em pouco tempo. Espere um minuto e tente de novo.");
    }
}
