using System.Collections.Concurrent;
using System.Net;
using System.Text;
using System.Text.Json;
using FixedIncome.Api.Middleware;
using FixedIncome.Tests.Shared;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace FixedIncome.Api.Tests;

[Collection("PostgreSQL")]
public class ContentTypeParameterTests(PostgreSqlFixture postgres) : ApiTestBase(postgres)
{
    private const string Asset =
        """{"name":"CDB Teste","issuer":"Banco X","assetType":"Cdb","indexType":"PreFixed","rate":10,"issueDate":"2025-01-02","maturityDate":"2027-01-04"}""";

    private const string UnsupportedEnvelope =
        """{"statusCode":415,"success":false,"message":"Não reconhecemos o formato dos dados enviados.","data":null,"fields":[]}""";

    private const string UnknownAssetRoute = "/api/assets/00000000-0000-0000-0000-000000000001";

    private static readonly (HttpMethod Method, string Route)[] WriteRoutes =
    [
        (HttpMethod.Post, "/api/assets"),
        (HttpMethod.Put, UnknownAssetRoute),
        (HttpMethod.Post, "/api/positions")
    ];

    // O que o servidor recebeu, para provar que o cliente de teste não reescreveu o cabeçalho.
    private ConcurrentQueue<string?> _received = null!;

    protected override void ConfigureTestSettings(IWebHostBuilder builder) =>
        builder.UseSetting("RateLimiting:WritesPerMinute", "1000");

    protected override void ConfigureTestServices(IServiceCollection services)
    {
        _received = new ConcurrentQueue<string?>();
        services.AddSingleton<IStartupFilter>(new ContentTypeCaptureStub(_received));
    }

    [Theory]
    [InlineData("application/json; charset=")]
    [InlineData("application/json; charset= ")]
    [InlineData("application/json; charset=\t")]
    [InlineData("application/json; x=")]
    [InlineData("application/json; boundary=")]
    [InlineData("application/json; x=1; y=")]
    [InlineData("text/json; charset=")]
    [InlineData("application/vnd.a+json; x=")]
    public async Task Parametro_vazio_no_fim_do_content_type_da_415_nas_rotas_de_escrita(string contentType)
    {
        foreach (var (method, route) in WriteRoutes)
        {
            // Arrange
            using var request = CreateRequest(method, route, contentType, "{}");

            // Act
            var response = await Client.SendAsync(request);

            // Assert
            Assert.Equal(HttpStatusCode.UnsupportedMediaType, response.StatusCode);
            Assert.Equal(UnsupportedEnvelope, await response.Content.ReadAsStringAsync());
            Assert.Equal(contentType, _received.Last());
        }
    }

    [Theory]
    [InlineData("application/json; charset=")]
    [InlineData("application/json; x=")]
    public async Task Parametro_vazio_no_fim_do_content_type_da_415_mesmo_sem_corpo(string contentType)
    {
        foreach (var (method, route) in WriteRoutes)
        {
            // Arrange
            using var request = CreateRequest(method, route, contentType, string.Empty);

            // Act
            var response = await Client.SendAsync(request);

            // Assert
            Assert.Equal(HttpStatusCode.UnsupportedMediaType, response.StatusCode);
            Assert.Equal(UnsupportedEnvelope, await response.Content.ReadAsStringAsync());
        }
    }

    [Theory]
    [InlineData("application/json;")]
    [InlineData("application/json; charset")]
    [InlineData("application/json; charset=;")]
    [InlineData("application/json; charset=; x=")]
    [InlineData("application/json; x")]
    [InlineData("application/json; x=;")]
    [InlineData("application/json; x=;charset=utf-8")]
    [InlineData("application/json; charset=utf-8; x=")]
    [InlineData("application/json; x=; y=")]
    [InlineData("application/json; charset==")]
    [InlineData("application/json; =x")]
    [InlineData("application/json; charset=\"")]
    public async Task Formas_aceitas_continuam_aceitas_nas_rotas_de_escrita(string contentType)
    {
        // Arrange
        using var createAsset = CreateRequest(HttpMethod.Post, "/api/assets", contentType, Asset);

        // Act
        var assetResponse = await Client.SendAsync(createAsset);
        using var assetJson = await ReadJsonAsync(assetResponse);
        var assetId = assetJson.RootElement.GetProperty("data").GetProperty("id").GetGuid();

        using var updateAsset = CreateRequest(HttpMethod.Put, $"/api/assets/{assetId}", contentType, Asset);
        var updateResponse = await Client.SendAsync(updateAsset);

        var position = JsonSerializer.Serialize(new { assetId, investedAmount = 1000, applicationDate = "2025-01-02" });
        using var createPosition = CreateRequest(HttpMethod.Post, "/api/positions", contentType, position);
        var positionResponse = await Client.SendAsync(createPosition);

        // Assert
        Assert.Equal(HttpStatusCode.Created, assetResponse.StatusCode);
        Assert.Equal(HttpStatusCode.OK, updateResponse.StatusCode);
        Assert.Equal(HttpStatusCode.Created, positionResponse.StatusCode);
        Assert.All(_received, received => Assert.Equal(contentType, received));
    }

    [Theory]
    [InlineData("application/json; charset=\"\"", HttpStatusCode.UnsupportedMediaType)]
    [InlineData("application/json; charset=xyz", HttpStatusCode.UnsupportedMediaType)]
    [InlineData("text/plain; charset=", HttpStatusCode.UnsupportedMediaType)]
    [InlineData("multipart/form-data; boundary=", HttpStatusCode.BadRequest)]
    public async Task Outros_cabecalhos_recusados_mantem_o_status(string contentType, HttpStatusCode expected)
    {
        foreach (var (method, route) in WriteRoutes)
        {
            // Arrange
            using var request = CreateRequest(method, route, contentType, "{}");

            // Act
            var response = await Client.SendAsync(request);

            // Assert
            Assert.Equal(expected, response.StatusCode);
            Assert.Equal(contentType, _received.Last());
        }
    }

    [Theory]
    [InlineData("application/json; charset=")]
    [InlineData("application/json; x=")]
    [InlineData("multipart/form-data; boundary=")]
    [InlineData("application/json; charset=xyz")]
    public async Task Leitura_sem_corpo_ignora_o_content_type_malformado(string contentType)
    {
        // Arrange
        using var request = CreateRequest(HttpMethod.Get, "/api/assets", contentType, string.Empty);

        // Act
        var response = await Client.SendAsync(request);

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(contentType, _received.Last());
    }

    [Fact]
    public async Task ArgumentOutOfRangeException_de_outra_origem_continua_500_com_log_de_erro()
    {
        // Arrange
        var logger = new LoggerStub();
        var middleware = new ExceptionHandlingMiddleware(
            _ => throw new ArgumentOutOfRangeException("length"), logger);
        var context = new DefaultHttpContext();
        context.Request.ContentType = "application/json; charset=";
        context.Response.Body = new MemoryStream();

        // Act
        await middleware.InvokeAsync(context);

        // Assert
        Assert.Equal(500, context.Response.StatusCode);
        Assert.Equal(LogLevel.Error, Assert.Single(logger.Levels));
    }

    private static HttpRequestMessage CreateRequest(HttpMethod method, string route, string contentType, string body)
    {
        var content = new ByteArrayContent(Encoding.UTF8.GetBytes(body));
        content.Headers.TryAddWithoutValidation("Content-Type", contentType);
        return new HttpRequestMessage(method, route) { Content = content };
    }

    private sealed class ContentTypeCaptureStub(ConcurrentQueue<string?> received) : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use((context, following) =>
            {
                received.Enqueue(context.Request.ContentType);
                return following(context);
            });
            next(app);
        };
    }

    private sealed class LoggerStub : ILogger<ExceptionHandlingMiddleware>
    {
        public List<LogLevel> Levels { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter) => Levels.Add(logLevel);
    }
}
