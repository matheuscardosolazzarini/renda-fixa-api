using FixedIncome.Domain.Entities;
using FixedIncome.Domain.Enums;
using static FixedIncome.Domain.Tests.TestData.TestMarket;

namespace FixedIncome.Domain.Tests.Entities;

// Projeção com a última cotação fora da ordem da lista: casos B1, B2 e B3 da seção "Casos de
// referência" de docs/SPEC-F17-EXECUCAO.md. A última cotação pela data fica no meio da lista e não é
// o maior nem o menor valor.
public class PositionLastRateProjectionTests
{
    private const decimal Invested = 10_000m;

    [Fact]
    public void Cdi_projetado_usa_a_cotacao_do_dia_mais_recente_e_nao_a_ultima_da_lista()
    {
        // Arrange: caso B1. 03, 04 e 07/04 publicados e 08, 09 e 10/04 projetados com 0,05 (07/04).
        // Fator 1,00300374, bruto 10.030,04, IOF de 73% sobre 30,04 = 21,93, IR 22,5% sobre
        // 8,11 = 1,82. Com 0,04 ou 0,06 nos dias projetados o bruto seria 10.027,03 ou 10.033,05.
        var asset = CriarCdbDoCdi();
        var position = new Position(asset, Invested, new DateOnly(2025, 4, 3));
        var market = Create(new DateOnly(2025, 4, 8), SerieDeCdi());

        // Act
        var projection = position.Project(asset, new DateOnly(2025, 4, 11), market);

        // Assert
        Assert.Equal(10_030.04m, projection.GrossAmount, precision: 2);
        Assert.Equal(30.04m, projection.GrossYield, precision: 2);
        Assert.Equal(73m, projection.IofRate);
        Assert.Equal(21.93m, projection.IofAmount, precision: 2);
        Assert.Equal(22.5m, projection.TaxRate);
        Assert.Equal(1.82m, projection.TaxAmount, precision: 2);
        Assert.Equal(10_006.29m, projection.NetAmount, precision: 2);
        Assert.Equal(6, projection.BusinessDays);
        Assert.Equal(8, projection.ElapsedDays);
        Assert.True(projection.IsProjected);
        Assert.False(projection.IsEstimated);
    }

    [Fact]
    public void Cdi_na_data_padrao_usa_so_os_dias_publicados()
    {
        // Arrange: caso B2. Fator 1,00150074, bruto 10.015,01, IOF de 83% sobre 15,01 = 12,46,
        // IR 22,5% sobre 2,55 = 0,57.
        var asset = CriarCdbDoCdi();
        var position = new Position(asset, Invested, new DateOnly(2025, 4, 3));
        var market = Create(new DateOnly(2025, 4, 8), SerieDeCdi());

        // Act
        var projection = position.Project(asset, new DateOnly(2025, 4, 8), market);

        // Assert
        Assert.Equal(10_015.01m, projection.GrossAmount, precision: 2);
        Assert.Equal(83m, projection.IofRate);
        Assert.Equal(12.46m, projection.IofAmount, precision: 2);
        Assert.Equal(0.57m, projection.TaxAmount, precision: 2);
        Assert.Equal(10_001.98m, projection.NetAmount, precision: 2);
        Assert.Equal(3, projection.BusinessDays);
        Assert.Equal(5, projection.ElapsedDays);
        Assert.False(projection.IsProjected);
        Assert.False(projection.IsEstimated);
    }

    [Fact]
    public void Ipca_de_mes_encerrado_e_estimado_com_o_mes_mais_recente_e_nao_com_o_ultimo_da_lista()
    {
        // Arrange: caso B3. Abril encerrado e sem variação usa 0,50 (03/2025), com 20 de 20 dias
        // úteis. Fator 1,005 x 1,06^(20/252) = 1,0096584022, bruto 10.096,58, IOF zero em 30 dias,
        // IR 22,5% sobre 96,58 = 21,73. Com 1,00 ou 0,20 o bruto seria 10.146,82 ou 10.066,44.
        var asset = new FixedIncomeAsset(
            TestOwner.Id,
            "CDB IPCA+ 6%", "Banco Exemplo", AssetType.Cdb, IndexType.Ipca, 6m,
            new DateOnly(2025, 4, 1), new DateOnly(2027, 4, 1));
        var position = new Position(asset, Invested, new DateOnly(2025, 4, 1));
        var market = Create(
            new DateOnly(2025, 5, 5),
            Ipca("2025-02-01", 1.00m), Ipca("2025-03-01", 0.50m), Ipca("2025-01-01", 0.20m));

        // Act
        var projection = position.Project(asset, new DateOnly(2025, 5, 1), market);

        // Assert
        Assert.Equal(10_096.58m, projection.GrossAmount, precision: 2);
        Assert.Equal(0m, projection.IofAmount, precision: 2);
        Assert.Equal(22.5m, projection.TaxRate);
        Assert.Equal(21.73m, projection.TaxAmount, precision: 2);
        Assert.Equal(10_074.85m, projection.NetAmount, precision: 2);
        Assert.Equal(20, projection.BusinessDays);
        Assert.Equal(30, projection.ElapsedDays);
        Assert.True(projection.IsEstimated);
        Assert.False(projection.IsProjected);
    }

    private static FixedIncomeAsset CriarCdbDoCdi() =>
        new(TestOwner.Id, "CDB 100% CDI", "Banco Exemplo", AssetType.Cdb, IndexType.Cdi, 100m,
            new DateOnly(2025, 4, 3), new DateOnly(2027, 4, 5));

    private static IndexRate[] SerieDeCdi() =>
        [Cdi("2025-04-03", 0.04m), Cdi("2025-04-07", 0.05m), Cdi("2025-04-04", 0.06m)];
}
