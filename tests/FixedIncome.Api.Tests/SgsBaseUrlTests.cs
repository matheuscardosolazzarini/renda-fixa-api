using System.Collections.Concurrent;
using FixedIncome.Application.Providers;
using FixedIncome.Application.UseCases;
using FixedIncome.Domain.Enums;
using FixedIncome.Infrastructure.Context;
using FixedIncome.Tests.Shared;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace FixedIncome.Api.Tests;

// Endereço do SGS vindo de Sgs:BaseUrl (F16). Um servidor HTTP local faz o papel do Banco Central,
// para nenhum teste depender da internet.
public class SgsBaseUrlTests
{
    [Fact]
    public void Sem_sgs_base_url_o_cliente_aponta_para_o_banco_central()
    {
        // Arrange
        using var factory = CriarFabrica(null);

        // Act
        var client = CriarClienteDoSgs(factory.Services);

        // Assert
        Assert.Equal(new Uri("https://api.bcb.gov.br/"), client.BaseAddress);
    }

    [Theory]
    [InlineData("https://sgs.invalid", "https://sgs.invalid/")]
    [InlineData("HTTPS://sgs.invalid/base", "https://sgs.invalid/base/")]
    [InlineData("http://sgs.invalid:8080/a/b/?chave=1#trecho", "http://sgs.invalid:8080/a/b/")]
    public void Endereco_configurado_termina_em_barra_sem_query_nem_fragmento(string configurado, string esperado)
    {
        // Arrange
        using var factory = CriarFabrica(configurado);

        // Act
        var client = CriarClienteDoSgs(factory.Services);

        // Assert
        Assert.Equal(esperado, client.BaseAddress!.AbsoluteUri);
    }

    [Theory]
    [InlineData("", "/dados/serie/bcdata.sgs.12/dados")]
    [InlineData("/", "/dados/serie/bcdata.sgs.12/dados")]
    [InlineData("/sgs", "/sgs/dados/serie/bcdata.sgs.12/dados")]
    [InlineData("/sgs/", "/sgs/dados/serie/bcdata.sgs.12/dados")]
    [InlineData("/sgs?chave=1#trecho", "/sgs/dados/serie/bcdata.sgs.12/dados")]
    public async Task Consulta_vai_para_o_endereco_configurado(string sufixo, string caminhoEsperado)
    {
        // Arrange
        await using var server = await SgsServerStub.StartAsync();
        using var factory = CriarFabrica(server.Url + sufixo);
        using var scope = factory.Services.CreateScope();
        var provider = scope.ServiceProvider.GetRequiredService<IIndexRateProvider>();

        // Act
        var rates = await provider.FetchAsync(IndexType.Cdi, new DateOnly(2020, 1, 2), new DateOnly(2020, 1, 3));

        // Assert
        Assert.Equal(2, rates.Count());
        var request = Assert.Single(server.Requests);
        Assert.Equal(caminhoEsperado, request.Path);
        Assert.DoesNotContain("chave", request.Query);
        Assert.Contains("dataInicial=02/01/2020", Uri.UnescapeDataString(request.Query));
    }

    [Fact]
    public async Task Credencial_no_endereco_configurado_e_descartada_e_nao_vai_para_o_log()
    {
        // Arrange
        await using var server = await SgsServerStub.StartAsync();
        var log = new LogCapture();
        using var factory = CriarFabrica(server.Url.Replace("http://", "http://usuario:segredo-123@"))
            .WithWebHostBuilder(builder => builder.ConfigureLogging(logging => logging.AddProvider(log)));
        using var scope = factory.Services.CreateScope();
        var provider = scope.ServiceProvider.GetRequiredService<IIndexRateProvider>();

        // Act
        await provider.FetchAsync(IndexType.Cdi, new DateOnly(2020, 1, 2), new DateOnly(2020, 1, 3));

        // Assert
        // A linha com a URL prova que o log do HttpClient foi de fato capturado.
        Assert.Contains(log.Lines, line => line.Contains("bcdata.sgs.12"));
        Assert.DoesNotContain(log.Lines, line => line.Contains("segredo-123"));
        Assert.Equal(string.Empty, CriarClienteDoSgs(factory.Services).BaseAddress!.UserInfo);
    }

    private static HttpClient CriarClienteDoSgs(IServiceProvider services) =>
        services.GetRequiredService<IHttpClientFactory>().CreateClient(nameof(IIndexRateProvider));

    private static WebApplicationFactory<Program> CriarFabrica(string? baseUrl) =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Development");
            builder.UseSetting("IndexRatesImport:Enabled", "false");
            if (baseUrl is not null)
            {
                builder.UseSetting("Sgs:BaseUrl", baseUrl);
            }
        });
}

[Collection("PostgreSQL")]
public class SgsLocalServerImportTests : ApiTestBase, IAsyncLifetime
{
    // Inicializador de campo: roda antes do construtor da base, que já lê a URL.
    private readonly SgsServerStub _server = SgsServerStub.StartAsync().GetAwaiter().GetResult();

    public SgsLocalServerImportTests(PostgreSqlFixture postgres) : base(postgres)
    {
    }

    public Task InitializeAsync() => Task.CompletedTask;

    Task IAsyncLifetime.DisposeAsync() => _server.DisposeAsync().AsTask();

    protected override void ConfigureTestSettings(IWebHostBuilder builder) =>
        builder.UseSetting("Sgs:BaseUrl", _server.Url);

    [Fact]
    public async Task Importacao_grava_as_cotacoes_do_servidor_configurado()
    {
        // Arrange
        using var scope = Services.CreateScope();
        var useCase = scope.ServiceProvider.GetRequiredService<IImportIndexRatesUseCase>();

        // Act
        var response = await useCase.ExecuteAsync();

        // Assert
        Assert.True(response.Success);
        var rates = scope.ServiceProvider.GetRequiredService<FixedIncomeDbContext>().IndexRates
            .Select(r => new { r.IndexType, r.ReferenceDate, r.Value })
            .ToList()
            .OrderBy(r => r.IndexType.ToString()).ThenBy(r => r.ReferenceDate)
            .ToList();
        Assert.Equal(
            [
                new { IndexType = IndexType.Cdi, ReferenceDate = new DateOnly(2020, 1, 2), Value = 0.017089m },
                new { IndexType = IndexType.Cdi, ReferenceDate = new DateOnly(2020, 1, 3), Value = 0.017089m },
                new { IndexType = IndexType.Ipca, ReferenceDate = new DateOnly(2020, 1, 1), Value = 0.21m }
            ],
            rates);
        Assert.Contains(_server.Requests, r => r.Path == "/dados/serie/bcdata.sgs.12/dados");
        Assert.Contains(_server.Requests, r => r.Path == "/dados/serie/bcdata.sgs.433/dados");
    }
}

internal sealed class LogCapture : ILoggerProvider, ILogger
{
    private readonly ConcurrentQueue<string> _lines = new();

    public IReadOnlyCollection<string> Lines => _lines.ToArray();

    public ILogger CreateLogger(string categoryName) => this;

    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

    public bool IsEnabled(LogLevel logLevel) => true;

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
        Func<TState, Exception?, string> formatter) => _lines.Enqueue(formatter(state, exception));

    public void Dispose()
    {
    }
}

// Faz o papel do SGS: responde às séries 12 (CDI) e 433 (IPCA) e guarda o que foi pedido.
internal sealed class SgsServerStub : IAsyncDisposable
{
    private readonly WebApplication _app;
    private readonly ConcurrentQueue<(string Path, string Query)> _requests = new();

    private SgsServerStub(WebApplication app) => _app = app;

    public string Url => _app.Urls.Single();

    public IReadOnlyCollection<(string Path, string Query)> Requests => _requests.ToArray();

    public static async Task<SgsServerStub> StartAsync()
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        var app = builder.Build();
        var server = new SgsServerStub(app);

        app.Run(async context =>
        {
            var path = context.Request.Path.Value!;
            server._requests.Enqueue((path, context.Request.QueryString.Value!));
            var json = path.EndsWith("bcdata.sgs.433/dados")
                ? """[{"data":"01/01/2020","valor":"0.21"}]"""
                : """[{"data":"02/01/2020","valor":"0.017089"},{"data":"03/01/2020","valor":"0.017089"}]""";
            context.Response.ContentType = "application/json";
            await context.Response.WriteAsync(json);
        });

        await app.StartAsync();
        return server;
    }

    public ValueTask DisposeAsync() => _app.DisposeAsync();
}
