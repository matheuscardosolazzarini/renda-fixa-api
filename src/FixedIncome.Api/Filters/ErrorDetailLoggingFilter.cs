using FixedIncome.Application.Common;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace FixedIncome.Api.Filters;

// Ponto único em que o detalhe técnico de uma resposta vai para o log. O que sai fora do MVC
// (middleware) já é coberto pelo ToString() da DomainException.
public class ErrorDetailLoggingFilter : IAlwaysRunResultFilter
{
    private readonly ILogger<ErrorDetailLoggingFilter> _logger;

    public ErrorDetailLoggingFilter(ILogger<ErrorDetailLoggingFilter> logger)
    {
        _logger = logger;
    }

    public void OnResultExecuting(ResultExecutingContext context)
    {
        if (context.Result is ObjectResult { Value: ApiResponse { LogDetail: { } detail } } result)
        {
            _logger.LogInformation("Resposta {StatusCode}: {Detail}", result.StatusCode, detail);
        }
    }

    public void OnResultExecuted(ResultExecutedContext context)
    {
    }
}
