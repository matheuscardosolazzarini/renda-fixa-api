using System.Text.Json.Serialization;
using FixedIncome.Domain.Common;

namespace FixedIncome.Application.Common;

// Base sem os campos do envelope, para não mudar a ordem deles no JSON: existe só para o filtro da
// Api ler o detalhe de qualquer ApiResponse<T>.
public abstract class ApiResponse
{
    protected ApiResponse(string? logDetail)
    {
        LogDetail = logDetail;
    }

    [JsonIgnore]
    public string? LogDetail { get; }
}

public class ApiResponse<T> : ApiResponse
{
    public int StatusCode { get; }
    public bool Success { get; }
    public string? Message { get; }
    public T? Data { get; }
    public IReadOnlyList<string> Fields { get; }

    private ApiResponse(
        int statusCode, bool success, string? message, T? data,
        string? logDetail = null, IReadOnlyList<string>? fields = null)
        : base(logDetail)
    {
        StatusCode = statusCode;
        Success = success;
        Message = message;
        Data = data;
        Fields = fields ?? [];
    }

    // Nomeada Ok em vez de Success: colide com a propriedade de instância Success (bool)
    // exigida pelo envelope de resposta — C# não permite propriedade e método com o
    // mesmo nome na mesma classe.
    public static ApiResponse<T> Ok(T data) => new(200, true, null, data);

    public static ApiResponse<T> Created(T data) => new(201, true, null, data);

    public static ApiResponse<T> NoContent() => new(204, true, null, default);

    public static ApiResponse<T> BadRequest(
        string message, string? logDetail = null, IReadOnlyList<string>? fields = null) =>
        Error(400, message, logDetail, fields);

    public static ApiResponse<T> BadRequest(DomainException exception) =>
        BadRequest(exception.Message, exception.Detail, exception.Fields);

    public static ApiResponse<T> NotFound(
        string message, string? logDetail = null, IReadOnlyList<string>? fields = null) =>
        Error(404, message, logDetail, fields);

    public static ApiResponse<T> Conflict(
        string message, string? logDetail = null, IReadOnlyList<string>? fields = null) =>
        Error(409, message, logDetail, fields);

    // Para erros que nascem no framework (405, 415...), fora dos casos de uso.
    public static ApiResponse<T> Error(
        int statusCode, string message, string? logDetail = null, IReadOnlyList<string>? fields = null) =>
        new(statusCode, false, message, default, logDetail, fields);

    public static ApiResponse<T> InternalError(string message) => Error(500, message);
}
