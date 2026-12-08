using FixedIncome.Domain.ValueObjects;
using FixedIncome.Domain.Common;

namespace FixedIncome.Domain.Tests.ValueObjects;

// Produtório do CDI da RN-09 (D-7). Valores esperados dos casos 1, 1-bis e 2 de
// docs/SPEC-F12-EXECUCAO.md, calculados à mão com truncamento em 16 casas a cada dia.
public class IndexAccumulationTests
{
    [Fact]
    public void CDI_acumulado_com_42_dias_no_limite_retorna_o_fator_exato()
    {
        // Arrange
        var rates = Enumerable.Repeat(20m, 42);

        // Act
        var factor = IndexAccumulation.CdiFactor(rates, 500m);

        // Assert
        Assert.Equal(4_398_046_511_104m, factor);
    }

    [Fact]
    public void CDI_acumulado_que_ultrapassa_o_limite_lanca_excecao_de_dominio()
    {
        // Arrange
        var rates = Enumerable.Repeat(20m, 43);

        // Act
        Action act = () => IndexAccumulation.CdiFactor(rates, 500m);

        // Assert
        var exception = Assert.Throws<DomainException>(act);
        Assert.Equal("O fator de crescimento está fora do intervalo representável.", exception.Message);
    }

    [Fact]
    public void CDI_com_taxa_no_teto_e_11895_dias_uteis_ainda_cabe()
    {
        // Arrange
        var rates = Enumerable.Repeat(0.05m, 11_895);

        // Act
        var factor = IndexAccumulation.CdiFactor(rates, 500m);

        // Assert
        Assert.True(factor > 7_000_000_000_000m);
    }

    [Fact]
    public void CDI_com_taxa_no_teto_e_11896_dias_uteis_estoura_com_excecao_de_dominio()
    {
        // Arrange
        var rates = Enumerable.Repeat(0.05m, 11_896);

        // Act
        Action act = () => IndexAccumulation.CdiFactor(rates, 500m);

        // Assert
        var exception = Assert.Throws<DomainException>(act);
        Assert.Equal("O fator de crescimento está fora do intervalo representável.", exception.Message);
    }

    [Fact]
    public void Sem_nenhuma_taxa_diaria_o_fator_e_um()
    {
        // Arrange
        var rates = Array.Empty<decimal>();

        // Act
        var factor = IndexAccumulation.CdiFactor(rates, 100m);

        // Assert
        Assert.Equal(1m, factor);
    }

    [Theory]
    [InlineData(4, 100, "1.00203307")] // (1 + a)^4 truncado = 1,0020330681766474
    [InlineData(5, 100, "1.00254198")] // 1,0025419807313130
    [InlineData(7, 100, "1.00356058")] // 1,0035605813714389
    [InlineData(7, 110, "1.00391724")] // (1 + b)^7 = 1,0039172364148334, com b = 0,000558668
    public void Fator_acumulado_trunca_em_16_casas_a_cada_dia_e_arredonda_em_8_no_final(
        int days, int percentOfCdi, string expected)
    {
        // Arrange: a = 0,050788% ao dia.
        var rates = Enumerable.Repeat(0.050788m, days).ToArray();

        // Act
        var factor = IndexAccumulation.CdiFactor(rates, percentOfCdi);

        // Assert
        Assert.Equal(decimal.Parse(expected, System.Globalization.CultureInfo.InvariantCulture), factor);
    }

    [Fact]
    public void Fator_acumulado_usa_a_taxa_de_cada_dia_na_ordem_recebida()
    {
        // Arrange: caso 1-bis. Três dias a 0,050788 e quatro a 0,051660; A3 = 1,0015244139572868 e
        // (1,0005166)^4 acumulado dá 1,00359557.
        var rates = new[] { 0.050788m, 0.050788m, 0.050788m, 0.051660m, 0.051660m, 0.051660m, 0.051660m };

        // Act
        var factor = IndexAccumulation.CdiFactor(rates, 100m);

        // Assert
        Assert.Equal(1.00359557m, factor);
    }
}
