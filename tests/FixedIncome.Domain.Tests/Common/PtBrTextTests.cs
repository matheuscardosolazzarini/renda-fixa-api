using System.Globalization;
using FixedIncome.Domain.Common;

namespace FixedIncome.Domain.Tests.Common;

// F16, D-4: o texto para a pessoa não depende da cultura do processo. "" é a invariante.
public class PtBrTextTests
{
    [Theory]
    [InlineData("en-US")]
    [InlineData("")]
    public void Os_doze_meses_saem_por_extenso_em_portugues(string culture)
    {
        // Arrange
        string[] expected =
        [
            "janeiro de 2019", "fevereiro de 2019", "março de 2019", "abril de 2019",
            "maio de 2019", "junho de 2019", "julho de 2019", "agosto de 2019",
            "setembro de 2019", "outubro de 2019", "novembro de 2019", "dezembro de 2019"
        ];

        // Act
        var months = InCulture(culture,
            () => Enumerable.Range(1, 12).Select(m => PtBrText.Month(new DateOnly(2019, m, 15))).ToArray());

        // Assert
        Assert.Equal(expected, months);
    }

    [Theory]
    [InlineData("en-US")]
    [InlineData("")]
    public void O_dia_sai_em_dia_mes_e_ano(string culture)
    {
        // Act
        var text = InCulture(culture, () => PtBrText.Date(new DateOnly(2026, 3, 5)));

        // Assert
        Assert.Equal("05/03/2026", text);
    }

    [Theory]
    [InlineData("en-US", "500", "500")]
    [InlineData("", "500", "500")]
    [InlineData("en-US", "1000", "1.000")]
    [InlineData("", "10000000000000000", "10.000.000.000.000.000")]
    [InlineData("en-US", "10000000000000000", "10.000.000.000.000.000")]
    [InlineData("en-US", "1234.5", "1.234,5")]
    public void O_numero_sai_com_ponto_de_milhar(string culture, string value, string expected)
    {
        // Arrange
        var number = decimal.Parse(value, CultureInfo.InvariantCulture);

        // Act
        var text = InCulture(culture, () => PtBrText.Number(number));

        // Assert
        Assert.Equal(expected, text);
    }

    private static T InCulture<T>(string name, Func<T> action)
    {
        var original = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(name);

        try
        {
            return action();
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }
}
