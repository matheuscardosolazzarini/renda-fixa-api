namespace FixedIncome.Api.Errors;

// Texto do envelope para os status que o framework devolve sem corpo.
public static class StatusCodeMessage
{
    public const string UnreadableRequest = "Não conseguimos ler os dados enviados. Confira e tente de novo.";

    public static string For(int statusCode) => statusCode switch
    {
        StatusCodes.Status401Unauthorized => "Entre na sua conta para continuar.",
        StatusCodes.Status404NotFound => "Não encontramos o que você procura.",
        StatusCodes.Status405MethodNotAllowed => "Esta operação não está disponível.",
        StatusCodes.Status415UnsupportedMediaType => "Não reconhecemos o formato dos dados enviados.",
        StatusCodes.Status503ServiceUnavailable =>
            "Não conseguimos confirmar o seu acesso agora. Espere um pouco e tente de novo.",
        _ => "Não foi possível concluir o pedido."
    };

    // Só para o corpo que não deu para ler. O For não leva o 413 nem o texto de leitura para não
    // mudar o que sai quando o próprio framework devolve um status sem corpo.
    public static string ForRejectedBody(int statusCode) => statusCode switch
    {
        StatusCodes.Status413PayloadTooLarge => "Os dados enviados são grandes demais.",
        StatusCodes.Status408RequestTimeout => For(statusCode),
        _ => UnreadableRequest
    };
}
