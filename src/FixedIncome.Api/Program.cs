using System.Text.Json.Serialization;
using FixedIncome.Api.Middleware;
using FixedIncome.Application;
using FixedIncome.Application.Common;
using FixedIncome.Infrastructure;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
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

builder.Services.AddApplication();
builder.Services.AddInfrastructure(connectionString);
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

        var message = $"Limite de {writesPerMinute} escritas por minuto atingido. Tente novamente em instantes.";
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
builder.Services.AddControllers()
    .AddJsonOptions(options => options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));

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

    options.InvalidModelStateResponseFactory = context =>
    {
        var fieldMessages = new List<string>();
        var hasBodyLevelFailure = false;

        foreach (var (key, entry) in context.ModelState)
        {
            if (entry is null || entry.Errors.Count == 0)
            {
                continue;
            }

            // "", "request" e "$" descrevem o corpo como um todo — parâmetro [FromBody] não
            // preenchido ou JSON estruturalmente ilegível, sem um campo específico a apontar
            // — não um campo do DTO. Tratados à parte, sem usar a mensagem original do
            // ASP.NET Core.
            if (key is "" or "request" or "$")
            {
                hasBodyLevelFailure = true;
                continue;
            }

            // Chaves "$.campo" vêm de falha de conversão de tipo dentro do corpo JSON; as
            // demais são nome de propriedade (validação) ou de parâmetro de rota/query.
            var fieldName = key.StartsWith("$.", StringComparison.Ordinal) ? key[2..] : key;

            foreach (var error in entry.Errors)
            {
                // A mensagem original do ASP.NET Core não é reaproveitada em nenhum ramo:
                // para "required" ela já é previsível, e para os demais casos (GUID/data
                // inválidos, falha de conversão de tipo) ela é a mensagem bruta do parser —
                // pode incluir path interno e nome completo do tipo .NET do DTO, que não
                // pode vazar. Em ambos os ramos, o nome do campo (a informação realmente
                // útil) já foi extraído da chave do ModelState acima.
                var fieldMessage = error.ErrorMessage.Contains("is required", StringComparison.OrdinalIgnoreCase)
                    ? $"O campo '{fieldName}' é obrigatório."
                    : $"O valor do campo '{fieldName}' é inválido.";

                fieldMessages.Add(fieldMessage);
            }
        }

        fieldMessages = fieldMessages.Distinct().ToList();

        // Uma mensagem específica por campo é sempre mais útil que a genérica de corpo
        // malformado, então a genérica só aparece quando nenhum campo específico pôde ser
        // identificado — evita repetir a mesma causa de duas formas diferentes (ex.: "corpo
        // malformado" e "campo assetId inválido" para a mesma requisição).
        List<string> messages = fieldMessages.Count > 0
            ? fieldMessages
            : hasBodyLevelFailure
                ? ["O corpo da requisição está ausente ou malformado."]
                : ["Requisição inválida."];

        var message = string.Join(" ", messages);

        var response = ApiResponse<object>.BadRequest(message);

        return new ObjectResult(response) { StatusCode = response.StatusCode };
    };
});

// Learn more about configuring Swagger/OpenAPI at https://aka.ms/aspnetcore/swashbuckle
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new() { Title = "FixedIncome API", Version = "v1" });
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

    var message = statusCode switch
    {
        StatusCodes.Status404NotFound => "Recurso não encontrado.",
        StatusCodes.Status405MethodNotAllowed => "Método HTTP não permitido para este recurso.",
        StatusCodes.Status415UnsupportedMediaType => "Tipo de conteúdo não suportado. Envie o corpo como application/json.",
        _ => "Não foi possível processar a requisição."
    };

    await httpContext.Response.WriteAsJsonAsync(ApiResponse<object>.Error(statusCode, message));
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
