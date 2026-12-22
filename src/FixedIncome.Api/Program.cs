using System.Text.Json.Serialization;
using FixedIncome.Api.Errors;
using FixedIncome.Api.Filters;
using FixedIncome.Api.Formatters;
using FixedIncome.Api.Middleware;
using FixedIncome.Application;
using FixedIncome.Application.Common;
using FixedIncome.Infrastructure;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Formatters;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using System.Globalization;
using System.Threading.RateLimiting;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.

// Dentro do container o banco não está em localhost — a variável de ambiente
// ConnectionStrings__DefaultConnection (convenção do ASP.NET Core para configuração
// aninhada, "__" equivale a ":") tem prioridade sobre o appsettings, sem removê-lo: é o
// que mantém `dotnet run` local funcionando com appsettings.Development.json.
var connectionString = Environment.GetEnvironmentVariable("ConnectionStrings__DefaultConnection")
    ?? builder.Configuration.GetConnectionString("DefaultConnection");

// R-17: uma exceção não tratada sairia com pilha e com exit code 134/139 (aborto do runtime), que
// um orquestrador leria como falha de memória. Mensagem direta e exit 1 deixam a causa óbvia.
if (string.IsNullOrWhiteSpace(connectionString))
{
    Console.Error.WriteLine(
        "Connection string do banco não configurada. Defina a variável de ambiente "
        + "ConnectionStrings__DefaultConnection ou a chave ConnectionStrings:DefaultConnection "
        + "na configuração (appsettings).");
    return 1;
}

const string writeLimitConfigurationKey = "RateLimiting:WritesPerMinute";
const string knownNetworksConfigurationKey = "ForwardedHeaders:KnownNetworks";
var writeLimitValue = builder.Configuration[writeLimitConfigurationKey];
var writesPerMinute = 30;
if (writeLimitValue is not null
    && (!int.TryParse(writeLimitValue, NumberStyles.Integer, CultureInfo.InvariantCulture, out writesPerMinute)
        || writesPerMinute <= 0))
{
    Console.Error.WriteLine(
        $"Configuração inválida para {writeLimitConfigurationKey}: informe um inteiro positivo.");
    return 1;
}

var knownNetworksSection = builder.Configuration.GetSection(knownNetworksConfigurationKey);
var knownNetworkValues = knownNetworksSection.GetChildren().Select(section => section.Value).ToArray();
var knownNetworks = new List<IPNetwork>();
foreach (var networkValue in knownNetworkValues)
{
    try
    {
        knownNetworks.Add(IPNetwork.Parse(networkValue!));
    }
    catch (Exception ex) when (ex is FormatException or ArgumentException)
    {
        Console.Error.WriteLine(
            $"Configuração inválida para {knownNetworksConfigurationKey}: '{networkValue}' não é um CIDR válido.");
        return 1;
    }
}

// Sem a chave, o provedor usa o Banco Central. Presente e inválida (inclusive vazia) derruba a
// partida mesmo com a importação desligada. A mensagem não repete o valor, que pode ter credencial.
const string sgsBaseUrlConfigurationKey = "Sgs:BaseUrl";
var sgsBaseUrlValue = builder.Configuration[sgsBaseUrlConfigurationKey];
Uri? sgsBaseAddress = null;
if (sgsBaseUrlValue is not null)
{
    // O esquema precisa ser conferido: no Linux, "/caminho" vira uma URI absoluta file://.
    if (!Uri.TryCreate(sgsBaseUrlValue, UriKind.Absolute, out var sgsUri)
        || (sgsUri.Scheme != Uri.UriSchemeHttp && sgsUri.Scheme != Uri.UriSchemeHttps))
    {
        Console.Error.WriteLine(
            $"Configuração inválida para {sgsBaseUrlConfigurationKey}: informe uma URL absoluta http ou https.");
        return 1;
    }

    // Usuário e senha saem porque o log do HttpClient grava a URL inteira, e eles nem vão ao servidor.
    // Sem a barra final o HttpClient descartaria o último trecho do caminho.
    var sgsUriBuilder = new UriBuilder(sgsUri)
    {
        UserName = string.Empty,
        Password = string.Empty,
        Query = string.Empty,
        Fragment = string.Empty
    };
    if (!sgsUriBuilder.Path.EndsWith('/'))
    {
        sgsUriBuilder.Path += "/";
    }

    sgsBaseAddress = sgsUriBuilder.Uri;
}

builder.Services.AddApplication();
builder.Services.AddInfrastructure(connectionString, sgsBaseAddress);
builder.Services.AddIndexRatesImportJob(builder.Configuration);
builder.Services.AddHealthChecks();
builder.Services.AddRateLimiter(options =>
{
    // O limitador global cobre também novas rotas de escrita sem exigir atributo por action.
    options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(context =>
    {
        if (HttpMethods.IsPost(context.Request.Method)
            || HttpMethods.IsPut(context.Request.Method)
            || HttpMethods.IsPatch(context.Request.Method)
            || HttpMethods.IsDelete(context.Request.Method))
        {
            // O TestServer pode não fornecer IP remoto; a chave fixa mantém essas requisições na mesma partição.
            var partitionKey = context.Connection.RemoteIpAddress?.ToString() ?? "unknown";
            return RateLimitPartition.GetFixedWindowLimiter(partitionKey, _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = writesPerMinute,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0,
                AutoReplenishment = true
            });
        }

        return RateLimitPartition.GetNoLimiter("no-limiter");
    });

    options.OnRejected = async (context, cancellationToken) =>
    {
        context.HttpContext.Response.StatusCode = StatusCodes.Status429TooManyRequests;
        if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out TimeSpan retryAfter))
        {
            context.HttpContext.Response.Headers.RetryAfter = Math.Ceiling(retryAfter.TotalSeconds)
                .ToString(CultureInfo.InvariantCulture);
        }

        const string message = "Foram muitas alterações em pouco tempo. Espere um minuto e tente de novo.";
        await context.HttpContext.Response.WriteAsJsonAsync(ApiResponse<object>.Error(429, message), cancellationToken);
    };
});
builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor;
    // O ALB acrescenta o IP real ao fim do X-Forwarded-For; com limite 1, valores à esquerda não podem forjar a origem.
    options.ForwardLimit = 1;
    if (knownNetworkValues.Length > 0)
    {
        // Só proxies configurados como confiáveis podem encaminhar o IP; sem configuração, o padrão aceita só loopback.
        // Assim, uma conexão direta não troca de partição do limitador apenas enviando X-Forwarded-For.
        options.KnownNetworks.Clear();
        options.KnownProxies.Clear();
        foreach (var knownNetwork in knownNetworks)
        {
            options.KnownNetworks.Add(knownNetwork);
        }
    }
});

// Enums saem como texto no JSON, alinhado à decisão de persistir enums como texto no
// banco: um valor inserido no meio do enum (ex.: nova posição em AssetType) não pode
// mudar silenciosamente o contrato numérico da API.
builder.Services.AddControllers(options => options.Filters.Add<ErrorDetailLoggingFilter>())
    .AddJsonOptions(options => options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));

// O leitor de JSON padrão é trocado por um que recusa o Content-Type que ele não conseguiria ler.
builder.Services.AddOptions<MvcOptions>().Configure<IOptions<JsonOptions>, ILogger<SystemTextJsonInputFormatter>>(
    (options, json, logger) =>
    {
        var index = options.InputFormatters.IndexOf(
            options.InputFormatters.OfType<SystemTextJsonInputFormatter>().Single());
        options.InputFormatters[index] = new ReadableContentTypeJsonInputFormatter(json.Value, logger);
    });

// Sem isso, o contrato ApiResponse<T> só vale para o que passa pelo model binding: falha de
// desserialização, GUID/data inválidos na rota ou query e campo obrigatório ausente cairiam
// no ProblemDetails padrão do ASP.NET Core, quebrando o formato no caso de erro mais comum
// de qualquer integração — exatamente o que o [ApiController] devolve antes de a requisição
// chegar ao controller.
builder.Services.Configure<ApiBehaviorOptions>(options =>
{
    // Sem isso o [ApiController] transforma o 415 (e outros 4xx sem corpo) em ProblemDetails.
    // Com o mapeamento desligado eles saem vazios e o UseStatusCodePages abaixo escreve o envelope.
    options.SuppressMapClientErrors = true;

    options.InvalidModelStateResponseFactory = InvalidModelStateResponse.Create;
});

// Learn more about configuring Swagger/OpenAPI at https://aka.ms/aspnetcore/swashbuckle
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new() { Title = "FixedIncome API", Version = "v1" });
    options.SchemaFilter<RequiredValueSchemaFilter>();
});

var app = builder.Build();

FixedIncome.Infrastructure.DependencyInjection.LogIndexRatesImportStatus(app.Configuration, app.Logger);

// Deve vir antes do rate limiter e dos logs para que ambos usem o IP real do cliente.
app.UseForwardedHeaders();

// Não é chamado Database.Migrate() na inicialização: em ambiente com múltiplas instâncias
// duas poderiam migrar simultaneamente, e uma falha de migration impediria a aplicação de
// subir. A execução é manual:
// dotnet ef database update --project src/FixedIncome.Infrastructure --startup-project src/FixedIncome.Api

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseMiddleware<ExceptionHandlingMiddleware>();

// 404 de rota inexistente, 405 e 415 saem do framework sem corpo. Só respostas vazias passam por
// aqui: os 404 dos controllers já trazem o ApiResponse e não são sobrescritos.
app.UseStatusCodePages(async statusCodeContext =>
{
    var httpContext = statusCodeContext.HttpContext;
    var statusCode = httpContext.Response.StatusCode;

    await httpContext.Response.WriteAsJsonAsync(ApiResponse<object>.Error(statusCode, StatusCodeMessage.For(statusCode)));
});

app.UseRateLimiter();

app.UseHttpsRedirection();

app.UseAuthorization();

app.MapControllers();

// Liveness: só diz que o processo responde, sem checagem registrada e sem consultar o banco
// (o /health/ready com o PostgreSQL é da F10). Restrito a GET e HEAD: sem isso o MapHealthChecks
// aceita qualquer verbo.
app.MapHealthChecks("/health")
    .WithMetadata(new HttpMethodMetadata(new[] { "GET", "HEAD" }));

app.Run();

return 0;

public partial class Program
{
}
