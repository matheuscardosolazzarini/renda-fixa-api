using System.Text;
using FixedIncome.Api.Errors;
using FixedIncome.Application.Common;
using FixedIncome.Domain.Common;

namespace FixedIncome.Api.Middleware;

// Rede de segurança para exceção de domínio ou não tratada que escape de um caso de uso.
// Os casos de uso já convertem DomainException em BadRequest; isto não substitui aquele
// tratamento, cobre apenas o que não foi capturado ali.
public class ExceptionHandlingMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<ExceptionHandlingMiddleware> _logger;

    public ExceptionHandlingMiddleware(RequestDelegate next, ILogger<ExceptionHandlingMiddleware> logger)
    {
        _next = next;
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await _next(context);
        }
        catch (DomainException ex)
        {
            _logger.LogWarning(ex, "Violação de regra de negócio capturada pelo middleware.");
            await WriteResponseAsync(context, ApiResponse<object>.BadRequest(ex));
        }
        // Corpo que não dá para ler é erro de quem chama, e não da API: por isso Information.
        // A exceção do Kestrel herda desta e traz o status.
        catch (BadHttpRequestException ex)
        {
            var statusCode = ex.StatusCode is StatusCodes.Status413PayloadTooLarge or StatusCodes.Status408RequestTimeout
                ? ex.StatusCode
                : StatusCodes.Status400BadRequest;
            await WriteRejectedBodyAsync(context, ex, statusCode);
        }
        // Bytes que não batem com o charset declarado no Content-Type.
        catch (DecoderFallbackException ex)
        {
            await WriteRejectedBodyAsync(context, ex, StatusCodes.Status400BadRequest);
        }
        // O Kestrel entrega assim, e não como BadHttpRequestException, o tamanho de pedaço chunked
        // que não cabe num int. Qualquer outra IOException é falha da API.
        catch (IOException ex) when (ex.InnerException is OverflowException)
        {
            await WriteRejectedBodyAsync(context, ex, StatusCodes.Status400BadRequest);
        }
        // Cliente que desistiu não é falha da API. Sem resposta a quem responder: o 499 só aparece no
        // log. O cancelamento que o cliente não pediu cai no catch geral.
        catch (OperationCanceledException ex) when (context.RequestAborted.IsCancellationRequested)
        {
            _logger.LogInformation(ex, "Pedido cancelado pelo cliente.");
            if (!context.Response.HasStarted)
            {
                context.Response.StatusCode = StatusCodes.Status499ClientClosedRequest;
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Exceção não tratada capturada pelo middleware.");
            await WriteResponseAsync(
                context, ApiResponse<object>.InternalError("Ocorreu um erro interno. Tente novamente mais tarde."));
        }
    }

    private Task WriteRejectedBodyAsync(HttpContext context, Exception exception, int statusCode)
    {
        _logger.LogInformation(exception, "Corpo do pedido recusado com {StatusCode}.", statusCode);
        return WriteResponseAsync(
            context, ApiResponse<object>.Error(statusCode, StatusCodeMessage.ForRejectedBody(statusCode)));
    }

    private static Task WriteResponseAsync(HttpContext context, ApiResponse<object> response)
    {
        if (context.Response.HasStarted)
        {
            return Task.CompletedTask;
        }

        context.Response.StatusCode = response.StatusCode;
        return context.Response.WriteAsJsonAsync(response);
    }
}
