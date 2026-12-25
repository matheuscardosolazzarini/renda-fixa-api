using System.Text.Json.Serialization;
using FixedIncome.Api.Authentication;
using FixedIncome.Api.Errors;
using FixedIncome.Api.Filters;
using FixedIncome.Api.Formatters;
using FixedIncome.Api.Middleware;
using FixedIncome.Application;
using FixedIncome.Application.Common;
using FixedIncome.Infrastructure;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.HostFiltering;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Formatters;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using Microsoft.OpenApi.Models;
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

const string allowedHostsConfigurationKey = "AllowedHosts";
var allowedHosts = builder.Configuration[allowedHostsConfigurationKey]?.Split(
    ';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries) ?? [];

const string writeLimitConfigurationKey = "RateLimiting:WritesPerMinute";
const string knownNetworksConfigurationKey = "ForwardedHeaders:KnownNetworks";
if (ReadPositiveInt(builder.Configuration, writeLimitConfigurationKey, 30) is not { } writesPerMinute)
{
    return 1;
}

const string maxPositionsConfigurationKey = "Portfolio:MaxPositions";
if (ReadPositiveInt(builder.Configuration, maxPositionsConfigurationKey, 1000) is not { } maxPositions)
{
    return 1;
}

const string readLimitConfigurationKey = "RateLimiting:ReadsPerMinute";
if (ReadPositiveInt(builder.Configuration, readLimitConfigurationKey, 1200) is not { } readsPerMinute)
{
    return 1;
}

// O Detalhe do front faz 17 leituras em paralelo: 8 executando mais 128 na fila comportam 8 Detalhes
// abertos no mesmo instante.
const int concurrentReads = 8;
const int queuedReads = 128;
// O maior cadastro válido fica abaixo de 2 KB.
const long maxRequestBodyBytes = 16 * 1024;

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

builder.WebHost.ConfigureKestrel(options => options.Limits.MaxRequestBodySize = maxRequestBodyBytes);
builder.Services.Configure<HostFilteringOptions>(options =>
{
    // Sem isso o filtro nativo recusa o Host com uma página HTML em inglês.
    options.IncludeFailureMessage = false;
    // A lista sem os espaços em volta dos nomes, fixada na partida: preenchida, o framework não a relê.
    options.AllowedHosts = allowedHosts;
});
builder.Services.AddApplication();
builder.Services.AddSingleton(new PortfolioLimits(maxPositions));
builder.Services.AddInfrastructure(connectionString, sgsBaseAddress);
builder.Services.AddSigningKeyCache();
// Depois do AddApplication(), que registra o relógio de Brasília antes de o AddAuthentication tentar o do sistema.
builder.Services.AddTokenAuthentication();
builder.Services.AddIndexRatesImportJob(builder.Configuration);
builder.Services.AddHealthChecks();
builder.Services.AddRateLimiter(options =>
{
    // O limitador global cobre também novas rotas sem exigir atributo por action. A chave leva o tipo
    // além do IP: com a mesma chave, o primeiro pedido criaria o limite que vale para os dois tipos.
    // O simultâneo vem primeiro: o middleware tenta sem espera e, recusado, tenta de novo entrando na
    // fila. Com o limite por minuto na frente, a leitura que espera seria contada duas vezes.
    options.GlobalLimiter = PartitionedRateLimiter.CreateChained(
        PartitionedRateLimiter.Create<HttpContext, string>(context => IsWrite(context.Request)
            ? RateLimitPartition.GetNoLimiter("write")
            : RateLimitPartition.GetConcurrencyLimiter(PartitionKey(context), _ => new ConcurrencyLimiterOptions
            {
                PermitLimit = concurrentReads,
                QueueLimit = queuedReads,
                QueueProcessingOrder = QueueProcessingOrder.OldestFirst
            })),
        PartitionedRateLimiter.Create<HttpContext, string>(context =>
        {
            var permitLimit = IsWrite(context.Request) ? writesPerMinute : readsPerMinute;
            return RateLimitPartition.GetFixedWindowLimiter(PartitionKey(context), _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = permitLimit,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0,
                AutoReplenishment = true
            });
        }));

    options.OnRejected = async (context, cancellationToken) =>
    {
        context.HttpContext.Response.StatusCode = StatusCodes.Status429TooManyRequests;
        if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out TimeSpan retryAfter))
        {
            context.HttpContext.Response.Headers.RetryAfter = Math.Ceiling(retryAfter.TotalSeconds)
                .ToString(CultureInfo.InvariantCulture);
        }

        var message = IsWrite(context.HttpContext.Request)
            ? "Foram muitas alterações em pouco tempo. Espere um minuto e tente de novo."
            : "Foram muitas consultas em pouco tempo. Espere um minuto e tente de novo.";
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
    // O botão "Authorize" e, nas rotas que pedem token, o cadeado com o 401 e o 503.
    options.AddSecurityDefinition(JwtBearerDefaults.AuthenticationScheme, new OpenApiSecurityScheme
    {
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT"
    });
    options.OperationFilter<AuthenticatedOperationFilter>();
});

var app = builder.Build();

// O filtro nativo trata a lista vazia como "qualquer host", sem avisar: uma variável em branco num
// Compose desligaria a proteção em silêncio. Quem quer aceitar todos escreve "*".
// Depois do Build(): o migration bundle executa este arquivo até ali, sem appsettings.json.
if (allowedHosts.Length == 0)
{
    Console.Error.WriteLine(
        $"Configuração inválida para {allowedHostsConfigurationKey}: informe os nomes aceitos, separados por "
        + "ponto e vírgula, ou * para aceitar qualquer um.");
    return 1;
}

// Login (RN-23 e RN-24). Também depois do Build(), pelo mesmo motivo de cima. A mensagem não repete
// o valor, que pode ter credencial.
const string jwksUrlConfigurationKey = "Auth:JwksUrl";
if (!Uri.TryCreate(app.Configuration[jwksUrlConfigurationKey], UriKind.Absolute, out var jwksUrl)
    || (jwksUrl.Scheme != Uri.UriSchemeHttp && jwksUrl.Scheme != Uri.UriSchemeHttps)
    || jwksUrl.UserInfo.Length > 0)
{
    Console.Error.WriteLine(
        $"Configuração inválida para {jwksUrlConfigurationKey}: informe uma URL absoluta http ou https, sem "
        + "usuário e senha.");
    return 1;
}

foreach (var requiredKey in new[] { "Auth:Issuer", "Auth:Audience" })
{
    if (string.IsNullOrWhiteSpace(app.Configuration[requiredKey]))
    {
        Console.Error.WriteLine($"Configuração inválida para {requiredKey}: informe um valor que não seja em branco.");
        return 1;
    }
}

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

// RN-25: a resposta de rota protegida, inclusive o erro, não pode ficar guardada. O cabeçalho entra quando
// a resposta começa a sair, porque parte dos erros é escrita por quem está por fora deste ponto.
app.Use((context, next) =>
{
    if (!context.GetEndpoint().IsPublic())
    {
        context.Response.OnStarting(() =>
        {
            context.Response.Headers.CacheControl = "no-store";
            return Task.CompletedTask;
        });
    }

    return next(context);
});

app.UseRateLimiter();

app.UseHttpsRedirection();

// Escrito aqui, depois do limite de pedidos, para ele conter também quem manda token inválido. Sem esta
// linha o WebApplication põe a autenticação no começo do pipeline.
app.UseAuthentication();

app.UseAuthorization();

app.MapControllers();

// Liveness: só diz que o processo responde, sem checagem registrada e sem consultar o banco
// (o /health/ready com o PostgreSQL é da F10). Restrito a GET e HEAD: sem isso o MapHealthChecks
// aceita qualquer verbo.
app.MapHealthChecks("/health")
    .WithMetadata(new HttpMethodMetadata(new[] { "GET", "HEAD" }))
    .DisableRateLimiting()
    .AllowAnonymous();

app.Run();

return 0;

// Leitura é todo método que não é de escrita.
static bool IsWrite(HttpRequest request) =>
    HttpMethods.IsPost(request.Method)
    || HttpMethods.IsPut(request.Method)
    || HttpMethods.IsPatch(request.Method)
    || HttpMethods.IsDelete(request.Method);

// O TestServer pode não fornecer IP remoto; a chave fixa mantém essas requisições na mesma partição.
static string PartitionKey(HttpContext context) =>
    (IsWrite(context.Request) ? "write:" : "read:") + (context.Connection.RemoteIpAddress?.ToString() ?? "unknown");

// Sem a chave vale o padrão. null é valor inválido, com o motivo já escrito na saída de erro.
static int? ReadPositiveInt(IConfiguration configuration, string key, int defaultValue)
{
    var value = configuration[key];
    if (value is null)
    {
        return defaultValue;
    }

    if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number) && number > 0)
    {
        return number;
    }

    Console.Error.WriteLine($"Configuração inválida para {key}: informe um inteiro positivo.");
    return null;
}

public partial class Program
{
}
