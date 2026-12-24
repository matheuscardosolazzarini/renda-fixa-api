using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using FixedIncome.Tests.Shared;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace FixedIncome.Api.Tests;

[Collection("PostgreSQL")]
public class WriteRateLimitTests(PostgreSqlFixture postgres) : ApiTestBase(postgres)
{
    [Fact]
    public async Task Trigesimo_primeiro_post_retorna_429_com_envelope_e_retry_after()
    {
        // Arrange
        var responses = new List<HttpResponseMessage>();

        // Act
        for (var index = 0; index < 31; index++)
        {
            responses.Add(await Client.PostAsJsonAsync("/api/assets", WriteRateLimitTestRequests.CreateAssetRequest()));
        }

        // Assert
        Assert.All(responses.Take(30), response => Assert.Equal(HttpStatusCode.Created, response.StatusCode));
        var rejected = responses[30];
        Assert.Equal(HttpStatusCode.TooManyRequests, rejected.StatusCode);
        Assert.True(rejected.Headers.TryGetValues("Retry-After", out var retryAfter));
        Assert.InRange(int.Parse(Assert.Single(retryAfter)), 1, 60);
        using var json = await ReadJsonAsync(rejected);
        Assert.Equal(429, json.RootElement.GetProperty("statusCode").GetInt32());
        Assert.False(json.RootElement.GetProperty("success").GetBoolean());
        Assert.Equal("Foram muitas alterações em pouco tempo. Espere um minuto e tente de novo.",
            json.RootElement.GetProperty("message").GetString());

        foreach (var response in responses)
        {
            response.Dispose();
        }
    }

    [Fact]
    public async Task Put_e_delete_compartilham_a_particao_com_post()
    {
        // Arrange
        var created = await Client.PostAsJsonAsync("/api/assets", WriteRateLimitTestRequests.CreateAssetRequest());
        using var createdJson = await ReadJsonAsync(created);
        var assetId = createdJson.RootElement.GetProperty("data").GetProperty("id").GetGuid();
        for (var index = 0; index < 28; index++)
        {
            Assert.Equal(HttpStatusCode.Created,
                (await Client.PostAsJsonAsync("/api/assets", WriteRateLimitTestRequests.CreateAssetRequest())).StatusCode);
        }

        var update = new
        {
            name = "CDB Banco X atualizado",
            issuer = "Banco X",
            assetType = "Cdb",
            indexType = "PreFixed",
            rate = 12,
            issueDate = "2025-01-01",
            maturityDate = "2027-01-01"
        };

        // Act
        var updated = await Client.PutAsJsonAsync($"/api/assets/{assetId}", update);
        var deleted = await Client.DeleteAsync($"/api/assets/{assetId}");

        // Assert
        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, deleted.StatusCode);
    }

    [Fact]
    public async Task Leitura_nao_gasta_o_limite_de_escritas()
    {
        // Arrange: a primeira requisição é de leitura.
        for (var index = 0; index < 35; index++)
        {
            Assert.Equal(HttpStatusCode.OK, (await Client.GetAsync("/api/assets")).StatusCode);
        }

        // Act
        var writes = new List<HttpStatusCode>();
        for (var index = 0; index < 31; index++)
        {
            writes.Add((await Client.PostAsJsonAsync(
                "/api/assets", WriteRateLimitTestRequests.CreateAssetRequest())).StatusCode);
        }

        // Assert
        Assert.All(writes.Take(30), status => Assert.Equal(HttpStatusCode.Created, status));
        Assert.Equal(HttpStatusCode.TooManyRequests, writes[30]);
    }

}

[Collection("PostgreSQL")]
public class ConfiguredWriteRateLimitTests(PostgreSqlFixture postgres) : ApiTestBase(postgres)
{
    [Fact]
    public async Task Limite_configurado_e_aplicado()
    {
        // Arrange
        var responses = new List<HttpResponseMessage>();

        // Act
        for (var index = 0; index < 6; index++)
        {
            responses.Add(await Client.PostAsJsonAsync("/api/assets", WriteRateLimitTestRequests.CreateAssetRequest()));
        }

        // Assert
        Assert.All(responses.Take(5), response => Assert.Equal(HttpStatusCode.Created, response.StatusCode));
        Assert.Equal(HttpStatusCode.TooManyRequests, responses[5].StatusCode);
        using var json = await ReadJsonAsync(responses[5]);
        Assert.Equal("Foram muitas alterações em pouco tempo. Espere um minuto e tente de novo.",
            json.RootElement.GetProperty("message").GetString());
    }

    protected override void ConfigureTestSettings(IWebHostBuilder builder) =>
        builder.UseSetting("RateLimiting:WritesPerMinute", "5");
}

[Collection("PostgreSQL")]
public class ForwardedWriteRateLimitTests(PostgreSqlFixture postgres) : ApiTestBase(postgres)
{
    [Fact]
    public async Task Ips_encaminhados_de_clientes_diferentes_criam_particoes_diferentes()
    {
        // Arrange
        using var firstClient = CreateClientWithForwardedIp("198.51.100.1");
        using var secondClient = CreateClientWithForwardedIp("198.51.100.2");

        // Act
        var firstResponses = new List<HttpResponseMessage>();
        for (var index = 0; index < 30; index++)
        {
            firstResponses.Add(await firstClient.PostAsJsonAsync("/api/assets", WriteRateLimitTestRequests.CreateAssetRequest()));
        }
        var secondResponse = await secondClient.PostAsJsonAsync("/api/assets", WriteRateLimitTestRequests.CreateAssetRequest());
        var firstRejected = await firstClient.PostAsJsonAsync("/api/assets", WriteRateLimitTestRequests.CreateAssetRequest());

        // Assert
        Assert.All(firstResponses, response => Assert.NotEqual(HttpStatusCode.TooManyRequests, response.StatusCode));
        Assert.NotEqual(HttpStatusCode.TooManyRequests, secondResponse.StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, firstRejected.StatusCode);
    }

    [Fact]
    public async Task ForwardLimit_um_usa_o_primeiro_ip_depois_do_remoto_confiavel()
    {
        // Arrange
        using var firstClient = CreateClientWithForwardedIp("1.1.1.1, 198.51.100.1");
        using var secondClient = CreateClientWithForwardedIp("2.2.2.2, 198.51.100.1");

        // Act
        var responses = new List<HttpResponseMessage>();
        for (var index = 0; index < 30; index++)
        {
            responses.Add(await firstClient.PostAsJsonAsync("/api/assets", WriteRateLimitTestRequests.CreateAssetRequest()));
        }
        var rejected = await secondClient.PostAsJsonAsync("/api/assets", WriteRateLimitTestRequests.CreateAssetRequest());

        // Assert
        Assert.All(responses, response => Assert.Equal(HttpStatusCode.Created, response.StatusCode));
        Assert.Equal(HttpStatusCode.TooManyRequests, rejected.StatusCode);
    }

    protected override void ConfigureTestSettings(IWebHostBuilder builder)
    {
        builder.UseSetting("ForwardedHeaders:KnownNetworks:0", "10.0.0.0/8");
        builder.UseSetting("ForwardedHeaders:ForwardLimit", "1");
    }

    protected override void ConfigureTestServices(IServiceCollection services) =>
        services.AddSingleton<IStartupFilter>(new RemoteIpStartupFilter(IPAddress.Parse("10.0.0.5")));

    private HttpClient CreateClientWithForwardedIp(string ip)
    {
        var client = CreateClient();
        client.DefaultRequestHeaders.Add("X-Forwarded-For", ip);
        return client;
    }

}

[Collection("PostgreSQL")]
public class UntrustedForwardedWriteRateLimitTests(PostgreSqlFixture postgres) : ApiTestBase(postgres)
{
    [Fact]
    public async Task Cabecalho_encaminhado_de_origem_nao_confiavel_e_ignorado()
    {
        // Arrange
        using var firstClient = CreateClientWithForwardedIp("198.51.100.1");
        using var secondClient = CreateClientWithForwardedIp("198.51.100.2");

        // Act
        var firstResponses = new List<HttpResponseMessage>();
        for (var index = 0; index < 30; index++)
        {
            firstResponses.Add(await firstClient.PostAsJsonAsync("/api/assets", WriteRateLimitTestRequests.CreateAssetRequest()));
        }
        var secondResponse = await secondClient.PostAsJsonAsync("/api/assets", WriteRateLimitTestRequests.CreateAssetRequest());

        // Assert
        Assert.All(firstResponses, response => Assert.Equal(HttpStatusCode.Created, response.StatusCode));
        Assert.Equal(HttpStatusCode.TooManyRequests, secondResponse.StatusCode);
    }

    protected override void ConfigureTestSettings(IWebHostBuilder builder) =>
        builder.UseSetting("ForwardedHeaders:KnownNetworks:0", "10.0.0.0/8");

    protected override void ConfigureTestServices(IServiceCollection services) =>
        services.AddSingleton<IStartupFilter>(new RemoteIpStartupFilter(IPAddress.Parse("203.0.113.9")));

    private HttpClient CreateClientWithForwardedIp(string ip)
    {
        var client = CreateClient();
        client.DefaultRequestHeaders.Add("X-Forwarded-For", ip);
        return client;
    }
}

internal static class WriteRateLimitTestRequests
{
    internal static object CreateAssetRequest() => new
    {
        name = "CDB Banco X",
        issuer = "Banco X",
        assetType = "Cdb",
        indexType = "PreFixed",
        rate = 12,
        issueDate = "2025-01-01",
        maturityDate = "2027-01-01"
    };
}

internal sealed class RemoteIpStartupFilter(IPAddress address) : IStartupFilter
{
    public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
    {
        app.Use(async (context, middlewareNext) =>
        {
            context.Connection.RemoteIpAddress = address;
            await middlewareNext();
        });
        next(app);
    };
}

public class InvalidRateLimitStartupTests
{
    private static readonly TimeSpan StartupTimeout = TimeSpan.FromSeconds(60);

    [Theory]
    [InlineData("0", "RateLimiting:WritesPerMinute")]
    [InlineData("-1", "RateLimiting:WritesPerMinute")]
    [InlineData("abc", "RateLimiting:WritesPerMinute")]
    [InlineData("0", "RateLimiting:ReadsPerMinute")]
    [InlineData("-1", "RateLimiting:ReadsPerMinute")]
    [InlineData("abc", "RateLimiting:ReadsPerMinute")]
    [InlineData("invalid-cidr", "ForwardedHeaders:KnownNetworks")]
    [InlineData("0", "Portfolio:MaxPositions")]
    [InlineData("-1", "Portfolio:MaxPositions")]
    [InlineData("abc", "Portfolio:MaxPositions")]
    public async Task Configuracao_invalida_impede_a_partida_com_exit_code_1(string value, string expectedKey)
    {
        // Arrange
        var apiDirectory = Path.GetDirectoryName(typeof(Program).Assembly.Location)!;
        var startInfo = new ProcessStartInfo("dotnet")
        {
            WorkingDirectory = apiDirectory,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };
        startInfo.ArgumentList.Add(Path.Combine(apiDirectory, "FixedIncome.Api.dll"));
        startInfo.Environment["ASPNETCORE_ENVIRONMENT"] = "Production";
        startInfo.Environment["DOTNET_ENVIRONMENT"] = "Production";
        startInfo.Environment["ASPNETCORE_URLS"] = "http://127.0.0.1:0";
        startInfo.Environment["ConnectionStrings__DefaultConnection"] = "Host=127.0.0.1;Database=test;Username=test;Password=test";
        startInfo.Environment.Remove("RateLimiting__WritesPerMinute");
        startInfo.Environment.Remove("RateLimiting__ReadsPerMinute");
        startInfo.Environment.Remove("ForwardedHeaders__KnownNetworks__0");
        startInfo.Environment.Remove("Portfolio__MaxPositions");
        // KnownNetworks é uma lista: a variável leva o índice do item.
        var index = expectedKey == "ForwardedHeaders:KnownNetworks" ? "__0" : string.Empty;
        startInfo.Environment[expectedKey.Replace(":", "__") + index] = value;
        using var process = new Process { StartInfo = startInfo };

        // Act
        process.Start();
        var stdoutTask = process.StandardOutput.ReadToEndAsync();
        var stderrTask = process.StandardError.ReadToEndAsync();
        using var timeout = new CancellationTokenSource(StartupTimeout);
        try
        {
            await process.WaitForExitAsync(timeout.Token);
        }
        catch (OperationCanceledException)
        {
            process.Kill(entireProcessTree: true);
            Assert.Fail("A API não encerrou sozinha diante da configuração inválida.");
        }
        var output = await stdoutTask + await stderrTask;

        // Assert
        Assert.Equal(1, process.ExitCode);
        Assert.Contains(expectedKey, output);
        Assert.DoesNotContain("   at ", output);
        Assert.DoesNotContain("Unhandled exception", output);
    }
}
