using System.Globalization;
using System.Text;

namespace FixedIncome.Infrastructure.Providers;

// Texto recebido do SGS que vai para uma mensagem de exceção e, dela, para o log: cortado no tamanho
// máximo e sem caracteres que quebrem a linha ou alterem a exibição.
internal static class SgsLogText
{
    public static string Clean(string? text, int maxLength)
    {
        var cleaned = new StringBuilder();

        // Por Rune, e não por char: há caracteres de formatação fora do plano básico.
        foreach (var rune in (text ?? string.Empty).EnumerateRunes())
        {
            if (cleaned.Length + rune.Utf16SequenceLength > maxLength)
            {
                break;
            }

            var unsafeForLog = Rune.GetUnicodeCategory(rune) is UnicodeCategory.Control
                or UnicodeCategory.Format
                or UnicodeCategory.LineSeparator
                or UnicodeCategory.ParagraphSeparator;

            cleaned.Append(unsafeForLog ? " " : rune.ToString());
        }

        return cleaned.ToString();
    }
}
