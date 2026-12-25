using System.Net;
using System.Net.Http.Json;
using FixedIncome.Application.Common;
using FixedIncome.Application.DTOs;
using FixedIncome.Application.UseCases;
using FixedIncome.Tests.Shared;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace FixedIncome.Api.Tests;

// RN-25: a resposta de rota que exige token, inclusive o erro, leva Cache-Control: no-store.
// O 413, o 408 e o 400 do Kestrel estão em RejectedBodyKestrelTests.
internal static class CacheControlAssert
{
    public static void NoStore(HttpResponseMessage response, HttpStatusCode expected)
    {
        Assert.Equal(expected, response.StatusCode);
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
    }
}

[Collection("PostgreSQL")]
public class CacheControlTests(PostgreSqlFixture postgres) : ApiTestBase(postgres)
{
    [Fact]
    public async Task Sucesso_200_201_e_204_de_rota_protegida_leva_no_store()
    {
        // Arrange
        var asset = new
        {
            name = "CDB Banco X",
            issuer = "Banco X",
            assetType = "Cdb",
            indexType = "PreFixed",
            rate = 10,
            issueDate = "2025-01-02",
            maturityDate = "2027-01-04"
        };

        // Act
        using var created = await Client.PostAsJsonAsync("/api/assets", asset);
        using var createdJson = await ReadJsonAsync(created);
        var id = createdJson.RootElement.GetProperty("data").GetProperty("id").GetGuid();
        using var list = await Client.GetAsync("/api/assets");
        using var summary = await Client.GetAsync("/api/portfolio/summary");
        using var deleted = await Client.DeleteAsync($"/api/assets/{id}");

        // Assert
        CacheControlAssert.NoStore(created, HttpStatusCode.Created);
        CacheControlAssert.NoStore(list, HttpStatusCode.OK);
        CacheControlAssert.NoStore(summary, HttpStatusCode.OK);
        CacheControlAssert.NoStore(deleted, HttpStatusCode.NoContent);
    }

    [Theory]
    [InlineData("POST", "/api/assets", "{}", HttpStatusCode.BadRequest)]
    [InlineData("POST", "/api/positions", "{", HttpStatusCode.BadRequest)]
    [InlineData("GET", "/api/assets/00000000-0000-0000-0000-000000000001", null, HttpStatusCode.NotFound)]
    [InlineData("GET", "/api/nao-existe", null, HttpStatusCode.NotFound)]
    [InlineData("DELETE", "/api/assets", null, HttpStatusCode.MethodNotAllowed)]
    public async Task Erro_de_rota_protegida_leva_no_store(
        string method, string path, string? body, HttpStatusCode expected)
    {
        // Arrange
        using var request = new HttpRequestMessage(new HttpMethod(method), path);
        if (body is not null)
        {
            request.Content = new StringContent(body, System.Text.Encoding.UTF8, "application/json");
        }

        // Act
        using var response = await Client.SendAsync(request);

        // Assert
        CacheControlAssert.NoStore(response, expected);
    }

    // As rotas vêm do próprio pipeline: uma rota protegida nova entra aqui sozinha.
    [Fact]
    public async Task O_401_de_toda_rota_protegida_e_de_rota_inexistente_leva_no_store()
    {
        // Arrange
        var routes = Services.GetRequiredService<EndpointDataSource>().Endpoints
            .OfType<RouteEndpoint>()
            .Where(endpoint => endpoint.Metadata.GetMetadata<IAllowAnonymous>() is null)
            .SelectMany(endpoint => endpoint.Metadata.GetMetadata<HttpMethodMetadata>()!.HttpMethods.Select(method =>
                (
                    Method: method,
                    Path: "/" + endpoint.RoutePattern.RawText!.TrimStart('/')
                        .Replace("{id}", Guid.NewGuid().ToString())
                )))
            .Append((Method: "GET", Path: "/api/nao-existe"))
            .ToList();
        Assert.True(routes.Count > 1);
        using var anonymous = CreateAnonymousClient();

        // Act
        var wrong = new List<string>();
        foreach (var route in routes)
        {
            using var response = await anonymous.SendAsync(
                new HttpRequestMessage(new HttpMethod(route.Method), route.Path));
            if (response.StatusCode != HttpStatusCode.Unauthorized
                || response.Headers.CacheControl?.ToString() != "no-store")
            {
                wrong.Add($"{route.Method} {route.Path}: {(int)response.StatusCode}");
            }
        }

        // Assert
        Assert.Empty(wrong);
    }

    [Theory]
    [InlineData("/api/indexes/Cdi?from=2026-01-01&to=2026-01-31", HttpStatusCode.OK)]
    [InlineData("/api/indexes/PreFixed?from=2026-01-01&to=2026-01-31", HttpStatusCode.BadRequest)]
    [InlineData("/swagger/v1/swagger.json", HttpStatusCode.OK)]
    public async Task Rota_publica_nao_ganha_o_cabecalho(string path, HttpStatusCode expected)
    {
        // Act
        using var response = await Client.GetAsync(path);

        // Assert
        Assert.Equal(expected, response.StatusCode);
        Assert.Null(response.Headers.CacheControl);
    }

    [Fact]
    public async Task Health_continua_com_o_cabecalho_do_proprio_health_check()
    {
        // Act
        using var response = await Client.GetAsync("/health");

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("no-store, no-cache", response.Headers.CacheControl?.ToString());
    }
}

[Collection("PostgreSQL")]
public class CacheControlRateLimitTests(PostgreSqlFixture postgres) : ApiTestBase(postgres)
{
    protected override void ConfigureTestSettings(IWebHostBuilder builder) =>
        builder.UseSetting("RateLimiting:ReadsPerMinute", "1");

    [Fact]
    public async Task O_429_leva_no_store_na_rota_protegida_e_nao_na_publica()
    {
        // Arrange
        using var first = await Client.GetAsync("/api/assets");

        // Act
        using var limited = await Client.GetAsync("/api/assets");
        using var limitedPublic = await Client.GetAsync("/api/indexes/Cdi?from=2026-01-01&to=2026-01-31");

        // Assert
        CacheControlAssert.NoStore(limited, HttpStatusCode.TooManyRequests);
        Assert.Equal(HttpStatusCode.TooManyRequests, limitedPublic.StatusCode);
        Assert.Null(limitedPublic.Headers.CacheControl);
    }
}

// O 500 é escrito pelo ExceptionHandlingMiddleware, que fica por fora de quem grava o cabeçalho.
[Collection("PostgreSQL")]
public class CacheControlUnhandledExceptionTests(PostgreSqlFixture postgres) : ApiTestBase(postgres)
{
    protected override void ConfigureTestServices(IServiceCollection services)
    {
        services.RemoveAll<IGetAllAssetsUseCase>();
        services.AddScoped<IGetAllAssetsUseCase, ThrowingUseCaseStub>();
    }

    [Fact]
    public async Task O_500_de_rota_protegida_leva_no_store()
    {
        // Act
        using var response = await Client.GetAsync("/api/assets");

        // Assert
        CacheControlAssert.NoStore(response, HttpStatusCode.InternalServerError);
    }

    private sealed class ThrowingUseCaseStub : IGetAllAssetsUseCase
    {
        public Task<ApiResponse<IEnumerable<AssetResponse>>> ExecuteAsync(Guid ownerId) =>
            throw new InvalidOperationException("Falha provocada pelo teste.");
    }
}

[Collection("PostgreSQL")]
public class CacheControlUnavailableKeysTests : ApiTestBase, IAsyncLifetime
{
    // Sem nada publicado, o servidor responde 503 e a API não tem chave nenhuma.
    private readonly JwksServerStub _server = Task.Run(JwksServerStub.StartAsync).GetAwaiter().GetResult();

    public CacheControlUnavailableKeysTests(PostgreSqlFixture postgres) : base(postgres)
    {
    }

    public Task InitializeAsync() => Task.CompletedTask;

    Task IAsyncLifetime.DisposeAsync() => _server.DisposeAsync().AsTask();

    protected override void ConfigureTestSettings(IWebHostBuilder builder) =>
        builder.UseSetting("Auth:JwksUrl", _server.Url);

    [Fact]
    public async Task O_503_de_quando_nao_da_para_conferir_o_token_leva_no_store()
    {
        // Act
        using var response = await Client.GetAsync("/api/assets");

        // Assert
        CacheControlAssert.NoStore(response, HttpStatusCode.ServiceUnavailable);
    }
}
