using FixedIncome.Domain.Common;
using FixedIncome.Domain.Entities;
using FixedIncome.Domain.Enums;
using FixedIncome.Domain.Tests.TestData;
using FixedIncome.Domain.ValueObjects;

namespace FixedIncome.Domain.Tests.Common;

// F16, D-7: cada exceção que já existe diz quais campos do pedido a causaram.
public class DomainExceptionFieldsTests
{
    private static readonly DateOnly Issue = new(2025, 1, 2);
    private static readonly DateOnly Maturity = new(2027, 1, 4);

    [Theory]
    [InlineData("", "Banco", "10", "2027-01-04", "name")]
    [InlineData("CDB", "", "10", "2027-01-04", "issuer")]
    [InlineData("CDB", "Banco", "0", "2027-01-04", "rate")]
    [InlineData("CDB", "Banco", "101", "2027-01-04", "rate")]
    [InlineData("CDB", "Banco", "1.1234567", "2027-01-04", "rate")]
    [InlineData("CDB", "Banco", "10", "2025-01-02", "maturityDate")]
    public void Titulo_invalido_aponta_o_campo_que_causou_o_erro(
        string name, string issuer, string rate, string maturity, string expectedField)
    {
        // Arrange
        var value = decimal.Parse(rate, System.Globalization.CultureInfo.InvariantCulture);

        // Act
        var exception = Assert.Throws<DomainException>(() => new FixedIncomeAsset(
            TestOwner.Id,
            name, issuer, AssetType.Cdb, IndexType.PreFixed, value, Issue, DateOnly.Parse(maturity)));

        // Assert
        Assert.Equal([expectedField], exception.Fields);
    }

    [Fact]
    public void Alterar_datas_de_titulo_com_depositos_aponta_emissao_e_vencimento()
    {
        // Arrange
        var asset = CreateAsset();

        // Act
        var exception = Assert.Throws<DomainException>(() => asset.Update(
            "CDB", "Banco", 10m, Issue.AddDays(1), Maturity, hasPositions: true));

        // Assert
        Assert.Equal(["issueDate", "maturityDate"], exception.Fields);
    }

    [Theory]
    [InlineData("0", "2025-06-02", "investedAmount")]
    [InlineData("10000000000000000", "2025-06-02", "investedAmount")]
    [InlineData("1.001", "2025-06-02", "investedAmount")]
    [InlineData("100", "2024-06-03", "applicationDate")]
    public void Deposito_invalido_aponta_o_campo_que_causou_o_erro(
        string amount, string applicationDate, string expectedField)
    {
        // Arrange
        var value = decimal.Parse(amount, System.Globalization.CultureInfo.InvariantCulture);

        // Act
        var exception = Assert.Throws<DomainException>(
            () => new Position(CreateAsset(), value, DateOnly.Parse(applicationDate)));

        // Assert
        Assert.Equal([expectedField], exception.Fields);
    }

    [Fact]
    public void Data_de_referencia_anterior_ao_deposito_aponta_reference_date()
    {
        // Arrange
        var asset = CreateAsset();
        var position = new Position(asset, 1000m, new DateOnly(2025, 6, 2));

        // Act
        var exception = Assert.Throws<DomainException>(
            () => position.Project(asset, new DateOnly(2025, 5, 30), TestMarket.Create()));

        // Assert
        Assert.Equal(["referenceDate"], exception.Fields);
    }

    [Fact]
    public void Cotacao_de_cdi_ausente_na_projecao_e_marcada_e_nao_aponta_campo()
    {
        // Arrange
        var asset = new FixedIncomeAsset(TestOwner.Id, "CDB", "Banco", AssetType.Cdb, IndexType.Cdi, 100m, Issue, Maturity);
        var position = new Position(asset, 1000m, new DateOnly(2025, 6, 2));

        // Act
        var exception = Assert.Throws<DomainException>(
            () => position.Project(asset, new DateOnly(2025, 6, 4), TestMarket.Create()));

        // Assert
        Assert.True(exception.IsMissingRate);
        Assert.Empty(exception.Fields);
    }

    [Fact]
    public void Periodo_invertido_aponta_from_e_to()
    {
        // Arrange
        var market = TestMarket.Create();

        // Act
        var exception = Assert.Throws<DomainException>(
            () => IndexAccumulation.Cdi(market, new DateOnly(2025, 6, 4), new DateOnly(2025, 6, 2)));

        // Assert
        Assert.Equal(["from", "to"], exception.Fields);
    }

    [Theory]
    [InlineData(IndexType.Cdi, "2025-06-02", "2025-06-02")]
    [InlineData(IndexType.Ipca, "2025-01-01", "2035-01-02")]
    public void Periodo_mensal_vazio_ou_acima_do_limite_aponta_from_e_to(IndexType indexType, string from, string to)
    {
        // Arrange
        var start = DateOnly.Parse(from);
        var end = DateOnly.Parse(to);

        // Act
        var exception = Assert.Throws<DomainException>(
            () => IndexAccumulation.EnsureMonthlyPeriod(indexType, start, end));

        // Assert
        Assert.Equal(["from", "to"], exception.Fields);
    }

    [Theory]
    [InlineData(IndexType.Cdi)]
    [InlineData(IndexType.Ipca)]
    public void Periodo_sem_cotacao_publicada_aponta_from_e_to_quando_ha_cotacao_no_banco(IndexType indexType)
    {
        // Arrange
        var market = TestMarket.Create(
            TestMarket.Cdi("2025-05-30", 0.05m), TestMarket.Ipca("2025-05-01", 0.3m));
        var from = new DateOnly(2025, 8, 1);
        var to = new DateOnly(2025, 8, 4);

        // Act
        var exception = Assert.Throws<DomainException>(() => Accumulate(indexType, market, from, to));

        // Assert
        Assert.Equal(["from", "to"], exception.Fields);
    }

    [Theory]
    [InlineData(IndexType.Cdi)]
    [InlineData(IndexType.Ipca)]
    public void Periodo_sem_nenhuma_cotacao_do_indexador_no_banco_nao_aponta_campo(IndexType indexType)
    {
        // Arrange
        var market = TestMarket.Create();
        var from = new DateOnly(2025, 8, 1);
        var to = new DateOnly(2025, 8, 4);

        // Act
        var exception = Assert.Throws<DomainException>(() => Accumulate(indexType, market, from, to));

        // Assert
        Assert.Empty(exception.Fields);
    }

    private static IndexAccumulationResult Accumulate(
        IndexType indexType, MarketData market, DateOnly from, DateOnly to) =>
        indexType == IndexType.Cdi
            ? IndexAccumulation.Cdi(market, from, to)
            : IndexAccumulation.Ipca(market, from, to);

    private static FixedIncomeAsset CreateAsset() =>
        new(TestOwner.Id, "CDB", "Banco", AssetType.Cdb, IndexType.PreFixed, 10m, Issue, Maturity);
}
