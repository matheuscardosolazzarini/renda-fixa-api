using System.Diagnostics;
using System.Net;
using System.Text.RegularExpressions;

namespace FixedIncome.Api.Tests;

// Processo real: o 400 do filtro de hosts sai sem corpo, o que o Client do ApiTestBase recusa. Os níveis
// de log são os do appsettings, porque o motivo da recusa precisa aparecer sem ajuste de quem opera.
public sealed class HostFilteringTests(
    HostFilteringTests.DefaultHostsProcess api, HostFilteringTests.AnyHostProcess anyHostApi,
    HostFilteringTests.SpacedHostsProcess spacedHostsApi)
    : IClassFixture<HostFilteringTests.DefaultHostsProcess>, IClassFixture<HostFilteringTests.AnyHostProcess>,
        IClassFixture<HostFilteringTests.SpacedHostsProcess>
{
    [Theory]
    [InlineData("localhost:8080")]
    [InlineData("127.0.0.1:18080")]
    [InlineData("[::1]:8080")]
    [InlineData("api:8080")]
    public async Task Host_da_lista_e_aceito_com_qualquer_porta(string host)
    {
        // Arrange
        using var client = new HttpClient();
        using var request = RequestWithHost(api.Port, "/health", host);

        // Act
        using var response = await client.SendAsync(request);

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Theory]
    [InlineData("exemplo.invalid", "/health")]
    [InlineData("exemplo.invalid:8080", "/api/assets")]
    [InlineData("192.0.2.10", "/health")]
    [InlineData("192.0.2.11:8080", "/api/assets")]
    public async Task Host_de_fora_da_lista_da_400_sem_corpo_e_o_motivo_vai_para_o_log(string host, string path)
    {
        // Arrange
        using var client = new HttpClient();
        using var request = RequestWithHost(api.Port, path, host);
        var logStart = api.LogLength;
        var name = host.Split(':')[0];

        // Act
        using var response = await client.SendAsync(request);
        var body = await response.Content.ReadAsStringAsync();
        var log = await api.WaitForLogAsync(
            $@"The host '{Regex.Escape(name)}(:\d+)?' does not match an allowed host", logStart);

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Empty(body);
        Assert.Contains("info: Microsoft.AspNetCore.HostFiltering.HostFilteringMiddleware", log);
    }

    [Theory]
    [InlineData("10.20.1.5:8080")]
    [InlineData("exemplo.invalid")]
    public async Task Com_asterisco_qualquer_host_e_aceito(string host)
    {
        // Arrange
        using var client = new HttpClient();
        using var request = RequestWithHost(anyHostApi.Port, "/health", host);

        // Act
        using var response = await client.SendAsync(request);

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Espaco_depois_do_ponto_e_virgula_nao_tira_o_nome_da_lista()
    {
        // Arrange
        using var client = new HttpClient();
        using var request = RequestWithHost(spacedHostsApi.Port, "/health", "api:8080");

        // Act
        using var response = await client.SendAsync(request);

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    private static HttpRequestMessage RequestWithHost(int port, string path, string host)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, $"http://127.0.0.1:{port}{path}");
        request.Headers.Host = host;

        return request;
    }

    // A lista é a do appsettings.json: uma variável da máquina não pode trocá-la.
    public sealed class DefaultHostsProcess : RejectedBodyKestrelTests.ApiProcess
    {
        protected override void Configure(ProcessStartInfo startInfo) =>
            startInfo.Environment.Remove("AllowedHosts");
    }

    // Variável de ambiente, como a task definition da AWS define.
    public sealed class AnyHostProcess : RejectedBodyKestrelTests.ApiProcess
    {
        protected override void Configure(ProcessStartInfo startInfo) =>
            startInfo.Environment["AllowedHosts"] = "*";
    }

    public sealed class SpacedHostsProcess : RejectedBodyKestrelTests.ApiProcess
    {
        protected override void Configure(ProcessStartInfo startInfo) =>
            startInfo.Environment["AllowedHosts"] = "localhost; api";
    }
}
