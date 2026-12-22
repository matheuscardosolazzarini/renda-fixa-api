namespace FixedIncome.Application.Common;

// R-10: a causa mais comum de cotação ausente é a importação desligada ou ainda não executada. A
// dica cita a chave de configuração, então vai só para o log.
internal static class ImportHint
{
    public static string AppendTo(string? detail) =>
        $"{detail} A importação de cotações pode estar desligada (IndexRatesImport:Enabled) "
        + "ou ainda não ter rodado.";
}
