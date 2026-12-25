using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using FixedIncome.Api.Authentication;
using FixedIncome.Application.Common;
using FixedIncome.Tests.Shared;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace FixedIncome.Api.Tests;

// RN-25: toda rota exige token, a não ser que esteja anotada como pública.
[Collection("PostgreSQL")]
public class DenyByDefaultTests(PostgreSqlFixture postgres) : ApiTestBase(postgres)
{
    private static readonly string[] AllMethods = ["GET", "HEAD", "POST", "PUT", "PATCH", "DELETE", "OPTIONS"];

    [Fact]
    public async Task So_as_rotas_da_lista_sao_publicas_e_todas_as_outras_dao_401_sem_token()
    {
        // Arrange
        // A lista é fixa de propósito: abrir uma rota exige mudar este teste.
        string[] expectedPublic =
        [
            "GET /api/indexes/{indextype}",
            "GET /api/indexes/{indextype}/accumulated",
            "GET /api/indexes/{indextype}/monthly",
            "GET /health",
            "HEAD /health"
        ];
        var routes = Services.GetRequiredService<EndpointDataSource>().Endpoints
            .OfType<RouteEndpoint>()
            .SelectMany(endpoint =>
                (endpoint.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods ?? AllMethods).Select(method =>
                (
                    Method: method,
                    Pattern: "/" + endpoint.RoutePattern.RawText!.TrimStart('/'),
                    IsPublic: endpoint.Metadata.GetMetadata<IAllowAnonymous>() is not null
                )))
            .ToList();
        Assert.NotEmpty(routes);
        using var client = CreateAnonymousClient();

        // Act
        var open = new List<string>();
        foreach (var route in routes.Where(route => !route.IsPublic))
        {
            // Um valor que casa com o parâmetro, para o pedido chegar mesmo à rota.
            var path = route.Pattern.Replace("{id}", Guid.NewGuid().ToString()).Replace("{indexType}", "Cdi");
            Assert.DoesNotContain("{", path);
            using var response = await client.SendAsync(new HttpRequestMessage(new HttpMethod(route.Method), path));
            if (response.StatusCode != HttpStatusCode.Unauthorized)
            {
                open.Add($"{route.Method} {route.Pattern}: {(int)response.StatusCode}");
            }
        }

        // Assert
        Assert.Equal(
            expectedPublic,
            routes.Where(route => route.IsPublic)
                .Select(route => $"{route.Method} {route.Pattern.ToLowerInvariant()}")
                .Order(StringComparer.Ordinal));
        Assert.Contains(routes, route => !route.IsPublic);
        Assert.Empty(open);
    }

    [Theory]
    [InlineData("GET", "/API/ASSETS")]
    [InlineData("GET", "/api/assets/")]
    [InlineData("GET", "/Api/Portfolio/Summary/")]
    [InlineData("HEAD", "/api/assets")]
    [InlineData("OPTIONS", "/api/assets")]
    [InlineData("OPTIONS", "/api/indexes/Cdi")]
    [InlineData("OPTIONS", "/health")]
    [InlineData("GET", "/api/indexes")]
    [InlineData("GET", "/health/ready")]
    public async Task Outra_grafia_ou_outro_metodo_nao_abre_brecha(string method, string path)
    {
        // Arrange
        using var client = CreateAnonymousClient();

        // Act
        using var response = await client.SendAsync(new HttpRequestMessage(new HttpMethod(method), path));

        // Assert
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Theory]
    [InlineData("GET", "/api/nao-existe", HttpStatusCode.NotFound)]
    [InlineData("GET", "/", HttpStatusCode.NotFound)]
    [InlineData("DELETE", "/api/assets", HttpStatusCode.MethodNotAllowed)]
    [InlineData("PATCH", "/api/positions", HttpStatusCode.MethodNotAllowed)]
    [InlineData("POST", "/health", HttpStatusCode.MethodNotAllowed)]
    public async Task Rota_inexistente_e_metodo_errado_dao_401_sem_token_e_o_status_proprio_com_token(
        string method, string path, HttpStatusCode expected)
    {
        // Arrange
        using var anonymous = CreateAnonymousClient();

        // Act
        using var refused = await anonymous.SendAsync(new HttpRequestMessage(new HttpMethod(method), path));
        using var accepted = await Client.SendAsync(new HttpRequestMessage(new HttpMethod(method), path));

        // Assert
        Assert.Equal(HttpStatusCode.Unauthorized, refused.StatusCode);
        Assert.Equal(expected, accepted.StatusCode);
    }

    [Theory]
    [InlineData("GET", "/health")]
    [InlineData("HEAD", "/health")]
    [InlineData("GET", "/HEALTH/")]
    [InlineData("GET", "/api/indexes/Cdi?from=2026-01-01&to=2026-01-31")]
    [InlineData("GET", "/API/Indexes/Ipca/monthly/?from=2026-01-01&to=2026-01-31")]
    public async Task Rota_publica_responde_sem_token_e_ignora_um_token_que_nao_vale(string method, string path)
    {
        // Arrange
        using var anonymous = CreateAnonymousClient();
        using var withBadToken = CreateAnonymousClient();
        withBadToken.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", "abc");

        // Act
        using var response = await anonymous.SendAsync(new HttpRequestMessage(new HttpMethod(method), path));
        using var ignored = await withBadToken.SendAsync(new HttpRequestMessage(new HttpMethod(method), path));

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(HttpStatusCode.OK, ignored.StatusCode);
    }

    [Fact]
    public async Task Swagger_e_publico_em_development()
    {
        // Arrange
        using var client = CreateAnonymousClient();

        // Act
        using var response = await client.GetAsync("/swagger/v1/swagger.json");

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }
}

[Collection("PostgreSQL")]
public class ProductionSwaggerTests(PostgreSqlFixture postgres) : ApiTestBase(postgres)
{
    protected override void ConfigureTestSettings(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Production");
        // Sem o appsettings de Development não há connection string, e o Program não sobe. O banco dos
        // testes entra pelo descritor do DbContext.
        builder.UseSetting("ConnectionStrings:DefaultConnection", "Host=sem-banco;Database=teste;Username=teste");
    }

    [Theory]
    [InlineData("/swagger/v1/swagger.json")]
    [InlineData("/swagger/index.html")]
    public async Task Swagger_em_production_nao_responde(string path)
    {
        // Arrange
        using var anonymous = CreateAnonymousClient();

        // Act
        using var withoutToken = await anonymous.GetAsync(path);
        using var withToken = await Client.GetAsync(path);

        // Assert
        Assert.Equal(HttpStatusCode.Unauthorized, withoutToken.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, withToken.StatusCode);
    }
}

// Controller só de teste, sem anotação nenhuma: nasce protegido e lê a conta do token.
[ApiController]
[Route("api/sem-anotacao")]
public sealed class UnannotatedProbeController : ControllerBase
{
    [HttpGet]
    public IActionResult Get()
    {
        var response = ApiResponse<Guid>.Ok(User.GetAccountId());
        return StatusCode(response.StatusCode, response);
    }
}

[Collection("PostgreSQL")]
public class UnannotatedControllerTests(PostgreSqlFixture postgres) : ApiTestBase(postgres)
{
    protected override void ConfigureTestServices(IServiceCollection services) =>
        services.AddControllers().AddApplicationPart(typeof(UnannotatedProbeController).Assembly);

    [Fact]
    public async Task Controller_sem_anotacao_da_401_sem_token()
    {
        // Arrange
        using var client = CreateAnonymousClient();

        // Act
        using var response = await client.GetAsync("/api/sem-anotacao");

        // Assert
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Com_token_a_conta_e_o_sub_dele()
    {
        // Arrange
        var account = Guid.NewGuid();
        using var client = CreateClient(account);

        // Act
        using var response = await client.GetAsync("/api/sem-anotacao");

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = await ReadJsonAsync(response);
        Assert.Equal(account, json.RootElement.GetProperty("data").GetGuid());
    }
}

// D-8: o limite de pedidos vem antes da autenticação e contém também quem manda token que não vale.
[Collection("PostgreSQL")]
public class RateLimitBeforeAuthenticationTests : ApiTestBase, IAsyncLifetime
{
    private readonly JwksServerStub _server = Task.Run(JwksServerStub.StartAsync).GetAwaiter().GetResult();

    public RateLimitBeforeAuthenticationTests(PostgreSqlFixture postgres) : base(postgres)
    {
    }

    public Task InitializeAsync() => Task.CompletedTask;

    Task IAsyncLifetime.DisposeAsync() => _server.DisposeAsync().AsTask();

    protected override void ConfigureTestSettings(IWebHostBuilder builder)
    {
        builder.UseSetting("Auth:JwksUrl", _server.Url);
        builder.UseSetting("RateLimiting:ReadsPerMinute", "1");
    }

    [Fact]
    public async Task Acima_do_limite_o_token_invalido_recebe_429_sem_provocar_busca()
    {
        // Arrange
        _server.Publish(TestIdentityProvider.Key);
        var unknown = new TestToken(new TestSigningKey("inventada"), TestIdentityProvider.AccountId).Encode();
        using var client = CreateAnonymousClient();

        // Act
        // O primeiro gasta a leitura sem buscar chave: o texto não é um JWT.
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", "abc");
        using var first = await client.GetAsync("/api/assets");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", unknown);
        using var second = await client.GetAsync("/api/assets");

        // Assert
        Assert.Equal(HttpStatusCode.Unauthorized, first.StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, second.StatusCode);
        Assert.Equal(0, _server.RequestCount);
    }
}
