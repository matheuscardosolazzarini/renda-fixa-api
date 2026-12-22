using System.Globalization;

namespace FixedIncome.Domain.Common;

// Formatação dos textos lidos pela pessoa, sem depender da cultura do processo. Não usa
// CultureInfo("pt-BR"): num contêiner sem ICU os meses sairiam em inglês.
public static class PtBrText
{
    private static readonly string[] MonthNames =
    [
        "janeiro", "fevereiro", "março", "abril", "maio", "junho",
        "julho", "agosto", "setembro", "outubro", "novembro", "dezembro"
    ];

    private static readonly NumberFormatInfo NumberFormat = new()
    {
        NumberGroupSeparator = ".",
        NumberDecimalSeparator = ","
    };

    public static string Date(DateOnly date) => date.ToString("dd'/'MM'/'yyyy", CultureInfo.InvariantCulture);

    public static string Month(DateOnly date) =>
        $"{MonthNames[date.Month - 1]} de {date.Year.ToString(CultureInfo.InvariantCulture)}";

    public static string Number(decimal value) => value.ToString("#,##0.######", NumberFormat);
}
