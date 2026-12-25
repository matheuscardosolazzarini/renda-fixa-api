using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace FixedIncome.Api.Tests;

// Faz o papel do JWKS do renda-fixa-auth, em loopback e com HTTP de verdade: o prazo, o limite de
// tamanho e o redirecionamento só aparecem com um servidor respondendo.
internal sealed class JwksServerStub : IAsyncDisposable
{
    private const string Path = "/.well-known/jwks.json";

    private readonly WebApplication _app;
    private int _requestCount;
    private volatile RequestDelegate _respond = context =>
    {
        context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
        return Task.CompletedTask;
    };

    private JwksServerStub(WebApplication app) => _app = app;

    public string Url => _app.Urls.Single() + Path;

    public int RequestCount => Volatile.Read(ref _requestCount);

    public static string Document(params object?[] jwks) => JsonSerializer.Serialize(new { keys = jwks });

    public void Publish(params TestSigningKey[] keys) =>
        RespondWith(Document(keys.Select(key => (object)key.Jwk()).ToArray()));

    public void RespondWith(string body, int status = StatusCodes.Status200OK, string contentType = "application/json") =>
        Respond(context => WriteAsync(context, body, status, contentType));

    public void Respond(RequestDelegate respond) => _respond = respond;

    public static async Task WriteAsync(
        HttpContext context, string body, int status = StatusCodes.Status200OK, string contentType = "application/json")
    {
        var bytes = Encoding.UTF8.GetBytes(body);
        context.Response.StatusCode = status;
        context.Response.ContentType = contentType;
        context.Response.ContentLength = bytes.Length;
        await context.Response.Body.WriteAsync(bytes);
    }

    public async Task WaitForRequestsAsync(int count)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        while (RequestCount < count)
        {
            await Task.Delay(10, timeout.Token);
        }
    }

    public static async Task<JwksServerStub> StartAsync()
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        var app = builder.Build();
        var server = new JwksServerStub(app);

        app.Run(context =>
        {
            Interlocked.Increment(ref server._requestCount);
            return server._respond(context);
        });

        await app.StartAsync();
        return server;
    }

    public ValueTask DisposeAsync() => _app.DisposeAsync();
}
