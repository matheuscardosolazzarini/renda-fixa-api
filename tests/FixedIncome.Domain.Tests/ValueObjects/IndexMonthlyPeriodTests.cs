using FixedIncome.Domain.Common;
using FixedIncome.Domain.Enums;
using FixedIncome.Domain.ValueObjects;

namespace FixedIncome.Domain.Tests.ValueObjects;

// Validação do período da variação mensal (RN-20, D-6): ordem das datas, período vazio do CDI e
// limite de 120 meses contado pelas datas pedidas.
public class IndexMonthlyPeriodTests
{
    [Theory]
    [InlineData(IndexType.Cdi, "2016-12-15", "2026-12-15")] // exatamente 120 meses
    [InlineData(IndexType.Ipca, "2016-12-15", "2026-12-15")]
    [InlineData(IndexType.Cdi, "2016-01-31", "2026-01-31")]
    [InlineData(IndexType.Ipca, "2016-01-31", "2026-01-31")]
    [InlineData(IndexType.Cdi, "2016-02-29", "2026-02-28")] // AddMonths(120) de 29/02 cai em 28/02
    [InlineData(IndexType.Cdi, "9990-01-01", "9990-02-01")] // from + 120 meses passaria de DateOnly.MaxValue
    [InlineData(IndexType.Ipca, "9990-01-01", "9990-02-01")]
    [InlineData(IndexType.Cdi, "9999-01-01", "9999-12-31")]
    [InlineData(IndexType.Ipca, "9999-01-01", "9999-12-31")]
    public void Periodo_de_ate_120_meses_pelas_datas_pedidas_e_aceito(IndexType indexType, string from, string to)
    {
        // Arrange
        var requestedFrom = DateOnly.Parse(from);
        var requestedTo = DateOnly.Parse(to);

        // Act
        var exception = Record.Exception(
            () => IndexAccumulation.EnsureMonthlyPeriod(indexType, requestedFrom, requestedTo));

        // Assert
        Assert.Null(exception);
    }

    [Theory]
    [InlineData(IndexType.Cdi, "2016-12-15", "2026-12-16", "15/12/2016")] // um dia acima do limite
    [InlineData(IndexType.Ipca, "2016-12-15", "2026-12-16", "15/12/2016")]
    [InlineData(IndexType.Cdi, "2016-01-31", "2026-02-01", "31/01/2016")]
    [InlineData(IndexType.Ipca, "2016-01-31", "2026-02-01", "31/01/2016")]
    [InlineData(IndexType.Cdi, "2016-02-29", "2026-03-01", "29/02/2016")]
    public void Periodo_acima_de_120_meses_pelas_datas_pedidas_e_rejeitado(
        IndexType indexType, string from, string to, string fromInMessage)
    {
        // Arrange
        var requestedFrom = DateOnly.Parse(from);
        var requestedTo = DateOnly.Parse(to);

        // Act
        Action act = () => IndexAccumulation.EnsureMonthlyPeriod(indexType, requestedFrom, requestedTo);

        // Assert
        var exception = Assert.Throws<DomainException>(act);
        Assert.Contains("10 anos", exception.Message);
        Assert.Contains(fromInMessage, exception.Message);
    }

    [Theory]
    [InlineData(IndexType.Cdi)]
    [InlineData(IndexType.Ipca)]
    public void From_posterior_a_to_e_rejeitado_com_a_mensagem_de_datas_invertidas(IndexType indexType)
    {
        // Arrange
        var from = new DateOnly(2026, 11, 18);
        var to = new DateOnly(2026, 11, 17);

        // Act
        Action act = () => IndexAccumulation.EnsureMonthlyPeriod(indexType, from, to);

        // Assert
        var exception = Assert.Throws<DomainException>(act);
        Assert.Equal("A data inicial não pode ser depois da data final.", exception.Message);
    }

    [Fact]
    public void Cdi_com_from_igual_a_to_e_rejeitado_com_a_mesma_mensagem_da_rn_13()
    {
        // Arrange
        var day = new DateOnly(2026, 11, 17);

        // Act
        Action act = () => IndexAccumulation.EnsureMonthlyPeriod(IndexType.Cdi, day, day);

        // Assert
        var exception = Assert.Throws<DomainException>(act);
        Assert.Equal(
            "No CDI, a data final precisa ser depois da data inicial.",
            exception.Message);
    }

    [Fact]
    public void Ipca_com_from_igual_a_to_e_aceito()
    {
        // Arrange
        var day = new DateOnly(2026, 11, 17);

        // Act
        var exception = Record.Exception(() => IndexAccumulation.EnsureMonthlyPeriod(IndexType.Ipca, day, day));

        // Assert
        Assert.Null(exception);
    }

    [Fact]
    public void Pre_fixado_nao_tem_serie_e_lanca_argument_out_of_range()
    {
        // Arrange: o caso de uso recusa o pré-fixado antes de chegar aqui.
        var from = new DateOnly(2026, 1, 1);
        var to = new DateOnly(2026, 2, 1);

        // Act
        Action act = () => IndexAccumulation.EnsureMonthlyPeriod(IndexType.PreFixed, from, to);

        // Assert
        Assert.Throws<ArgumentOutOfRangeException>(act);
    }

    [Fact]
    public void Ordem_das_datas_vem_antes_do_periodo_vazio_e_antes_do_limite()
    {
        // Arrange: from posterior a to, e também a 120 meses de distância em módulo: vale a ordem.
        var from = new DateOnly(2026, 12, 15);
        var to = new DateOnly(2010, 1, 1);

        // Act
        Action act = () => IndexAccumulation.EnsureMonthlyPeriod(IndexType.Cdi, from, to);

        // Assert
        var exception = Assert.Throws<DomainException>(act);
        Assert.Equal("A data inicial não pode ser depois da data final.", exception.Message);
    }
}
