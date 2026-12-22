namespace FixedIncome.Application.Common;

internal static class EnumName
{
    // Só o nome de um valor: o Enum.TryParse aceitaria também lista ("Lci,Lca") e número ("1").
    public static bool TryParse<TEnum>(string text, out TEnum value) where TEnum : struct, Enum
    {
        foreach (var candidate in Enum.GetValues<TEnum>())
        {
            if (string.Equals(candidate.ToString(), text.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                value = candidate;
                return true;
            }
        }

        value = default;
        return false;
    }
}
