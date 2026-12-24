using System.Globalization;
using FixedIncome.Domain.Common;
using FixedIncome.Domain.Entities;
using FixedIncome.Domain.Enums;

namespace FixedIncome.Domain.Tests.Entities;

public class IndexRateTests
{
    [Fact]
    public void Cdi_valido_e_criado_com_tipo_data_e_valor()
    {
        // Arrange
        var date = new DateOnly(2026, 9, 14);

        // Act
        var rate = new IndexRate(IndexType.Cdi, date, 0.055131m);

        // Assert
        Assert.Equal(IndexType.Cdi, rate.IndexType);
        Assert.Equal(date, rate.ReferenceDate);
        Assert.Equal(0.055131m, rate.Value);
    }

    [Fact]
    public void Indexador_prefixado_e_rejeitado()
    {
        // Arrange
        var date = new DateOnly(2026, 9, 14);

        // Act
        Action act = () => new IndexRate(IndexType.PreFixed, date, 1m);

        // Assert
        Assert.Throws<DomainException>(act);
    }

    [Fact]
    public void Cdi_negativo_e_rejeitado()
    {
        // Arrange
        var date = new DateOnly(2026, 9, 14);

        // Act
        Action act = () => new IndexRate(IndexType.Cdi, date, -0.000001m);

        // Assert
        Assert.Throws<DomainException>(act);
    }

    [Fact]
    public void Cdi_zero_e_aceito()
    {
        // Arrange
        var date = new DateOnly(2026, 9, 14);

        // Act
        var rate = new IndexRate(IndexType.Cdi, date, 0m);

        // Assert
        Assert.Equal(0m, rate.Value);
    }

    [Fact]
    public void Ipca_negativo_no_primeiro_dia_do_mes_e_aceito()
    {
        // Arrange
        var month = new DateOnly(2026, 8, 1);

        // Act
        var rate = new IndexRate(IndexType.Ipca, month, -0.20m);

        // Assert
        Assert.Equal(-0.20m, rate.Value);
        Assert.Equal(month, rate.ReferenceDate);
    }

    [Fact]
    public void Ipca_positivo_no_primeiro_dia_do_mes_e_aceito()
    {
        // Arrange
        var month = new DateOnly(2026, 7, 1);

        // Act
        var rate = new IndexRate(IndexType.Ipca, month, 0.26m);

        // Assert
        Assert.Equal(IndexType.Ipca, rate.IndexType);
        Assert.Equal(0.26m, rate.Value);
    }

    [Theory]
    [InlineData("2026-07-02")]
    [InlineData("2026-07-31")]
    [InlineData("2026-02-28")]
    public void Ipca_fora_do_primeiro_dia_do_mes_e_rejeitado(string date)
    {
        // Arrange
        var referenceDate = DateOnly.Parse(date);

        // Act
        Action act = () => new IndexRate(IndexType.Ipca, referenceDate, 0.26m);

        // Assert
        Assert.Throws<DomainException>(act);
    }

    [Fact]
    public void Cdi_negativo_informa_que_o_valor_nao_pode_ser_negativo()
    {
        // Arrange
        var date = new DateOnly(2026, 9, 14);

        // Act
        Action act = () => new IndexRate(IndexType.Cdi, date, -0.000001m);

        // Assert
        var exception = Assert.Throws<DomainException>(act);
        Assert.Contains("CDI não pode ser negativo", exception.Message);
    }

    [Fact]
    public void Ipca_fora_do_primeiro_dia_do_mes_informa_que_a_data_deve_ser_o_primeiro_dia()
    {
        // Arrange
        var referenceDate = new DateOnly(2026, 7, 2);

        // Act
        Action act = () => new IndexRate(IndexType.Ipca, referenceDate, 0.26m);

        // Assert
        var exception = Assert.Throws<DomainException>(act);
        Assert.Contains("primeiro dia do mês", exception.Message);
    }

    [Fact]
    public void Indexador_prefixado_informa_que_so_ha_cotacao_para_cdi_e_ipca()
    {
        // Arrange
        var date = new DateOnly(2026, 9, 14);

        // Act
        Action act = () => new IndexRate(IndexType.PreFixed, date, 1m);

        // Assert
        var exception = Assert.Throws<DomainException>(act);
        Assert.Contains("Só há cotação para CDI e IPCA", exception.Message);
    }

    // Faixa plausível: limites inclusivos e os extremos das séries 12 e 433 do SGS.
    [Theory]
    [InlineData(IndexType.Cdi, "2020-08-06", "0.007469")]
    [InlineData(IndexType.Cdi, "1994-02-11", "3.970667")]
    [InlineData(IndexType.Cdi, "2026-09-14", "5")]
    [InlineData(IndexType.Ipca, "2026-09-01", "-10")]
    [InlineData(IndexType.Ipca, "2022-07-01", "-0.68")]
    [InlineData(IndexType.Ipca, "2010-06-01", "0")]
    [InlineData(IndexType.Ipca, "1990-03-01", "82.39")]
    [InlineData(IndexType.Ipca, "2026-09-01", "100")]
    public void Cotacao_dentro_da_faixa_plausivel_e_aceita(IndexType indexType, string date, string value)
    {
        // Arrange
        var referenceDate = DateOnly.Parse(date);
        var quote = decimal.Parse(value, CultureInfo.InvariantCulture);

        // Act
        var rate = new IndexRate(indexType, referenceDate, quote);

        // Assert
        Assert.Equal(quote, rate.Value);
    }

    [Theory]
    [InlineData(IndexType.Cdi, "-0.000001", "O valor do CDI não pode ser negativo.")]
    [InlineData(IndexType.Cdi, "5.000001", "O valor do CDI está fora da faixa aceita, de 0% a 5% ao dia.")]
    [InlineData(IndexType.Ipca, "-10.000001", "O valor do IPCA está fora da faixa aceita, de -10% a 100% no mês.")]
    [InlineData(IndexType.Ipca, "100.000001", "O valor do IPCA está fora da faixa aceita, de -10% a 100% no mês.")]
    public void Cotacao_fora_da_faixa_plausivel_e_rejeitada(IndexType indexType, string value, string message)
    {
        // Arrange
        var referenceDate = new DateOnly(2026, 9, 1);
        var quote = decimal.Parse(value, CultureInfo.InvariantCulture);

        // Act
        Action act = () => new IndexRate(indexType, referenceDate, quote);

        // Assert
        var exception = Assert.Throws<DomainException>(act);
        Assert.Equal(message, exception.Message);
    }

    [Theory]
    [InlineData(IndexType.Cdi, "-0.000001", "Cotação recusada de Cdi para 2026-09-01: -0.000001.")]
    [InlineData(IndexType.Cdi, "5.000001", "Cotação recusada de Cdi para 2026-09-01: 5.000001.")]
    [InlineData(IndexType.Ipca, "100.000001", "Cotação recusada de Ipca para 2026-09-01: 100.000001.")]
    public void Recusa_pela_faixa_leva_a_serie_a_data_e_o_valor_ao_log_em_qualquer_cultura(
        IndexType indexType, string value, string detail)
    {
        // Arrange
        var quote = decimal.Parse(value, CultureInfo.InvariantCulture);
        var previousCulture = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("pt-BR");

        try
        {
            // Act
            Action act = () => new IndexRate(indexType, new DateOnly(2026, 9, 1), quote);

            // Assert
            var exception = Assert.Throws<DomainException>(act);
            Assert.Equal(detail, exception.Detail);
        }
        finally
        {
            CultureInfo.CurrentCulture = previousCulture;
        }
    }
}
