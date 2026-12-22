namespace FixedIncome.Application.Common;

// Só CDI e IPCA têm cotação: o mesmo 400 sai nas três rotas de indexadores.
public static class UnsupportedIndexType
{
    public const string Message = "Só temos cotações do CDI e da inflação (IPCA).";

    public static ApiResponse<T> Response<T>() => ApiResponse<T>.BadRequest(Message, fields: ["indexType"]);
}
