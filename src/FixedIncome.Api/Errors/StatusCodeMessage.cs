namespace FixedIncome.Api.Errors;

// Texto do envelope para os status que o framework devolve sem corpo.
public static class StatusCodeMessage
{
    public static string For(int statusCode) => statusCode switch
    {
        StatusCodes.Status404NotFound => "Não encontramos o que você procura.",
        StatusCodes.Status405MethodNotAllowed => "Esta operação não está disponível.",
        StatusCodes.Status415UnsupportedMediaType => "Não reconhecemos o formato dos dados enviados.",
        _ => "Não foi possível concluir o pedido."
    };
}
