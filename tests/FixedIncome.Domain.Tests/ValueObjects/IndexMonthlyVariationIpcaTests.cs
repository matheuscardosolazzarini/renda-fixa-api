using FixedIncome.Domain.Common;
using FixedIncome.Domain.Entities;
using FixedIncome.Domain.ValueObjects;
using static FixedIncome.Domain.Tests.TestData.TestMarket;

namespace FixedIncome.Domain.Tests.ValueObjects;

// Variação mensal do IPCA (RN-20). Valores esperados dos casos 12 e 13 da seção "Casos de
// referência" de docs/SPEC-F15-EXECUCAO.md. Sem pro rata, o item é o mês de competência cheio e
// IsPartial é sempre falso (D-4).
public class IndexMonthlyVariationIpcaTests
{
    private static DateOnly D(string date) => DateOnly.Parse(date);

    // I-2022: série 433 de 01/2022 a 12/2022.
    private static IndexRate[] Serie2022() =>
    [
        Ipca("2022-01-01", 0.54m), Ipca("2022-02-01", 1.01m), Ipca("2022-03-01", 1.62m),
        Ipca("2022-04-01", 1.06m), Ipca("2022-05-01", 0.47m), Ipca("2022-06-01", 0.67m),
        Ipca("2022-07-01", -0.68m), Ipca("2022-08-01", -0.36m), Ipca("2022-09-01", -0.29m),
        Ipca("2022-10-01", 0.59m), Ipca("2022-11-01", 0.41m), Ipca("2022-12-01", 0.62m)
    ];

    // I-2026b: série 433 de 01/2026 a 09/2026, com deflação em agosto.
    private static IndexRate[] Serie2026AteSetembro() =>
    [
        Ipca("2026-01-01", 0.33m), Ipca("2026-02-01", 0.70m), Ipca("2026-03-01", 0.88m),
        Ipca("2026-04-01", 0.67m), Ipca("2026-05-01", 0.58m), Ipca("2026-06-01", 0.16m),
        Ipca("2026-07-01", 0.07m), Ipca("2026-08-01", -0.32m), Ipca("2026-09-01", 0.82m)
    ];

    // I-2026a: a de cima mais outubro e novembro, último publicado 11/2026.
    private static IndexRate[] Serie2026AteNovembro() =>
        Serie2026AteSetembro().Concat([Ipca("2026-10-01", 0.14m), Ipca("2026-11-01", 0.36m)]).ToArray();

    private static IndexMonthlyItem Item(
        string month, string from, string effectiveTo, decimal percentage) =>
        new(D(month), D(from), D(effectiveTo), percentage, false);

    // Cada item é a RN-13 com as datas dele (D-1) e a resposta traz o effectiveTo da RN-13 para o
    // período pedido. Não confere a composição dos itens com o acumulado do período.
    private static void AssertItemsMatchRn13(
        MarketData market, IndexMonthlyVariation result, DateOnly from, DateOnly to)
    {
        foreach (var item in result.Months)
        {
            var rn13 = IndexAccumulation.Ipca(market, item.From, item.EffectiveTo);

            Assert.Equal(rn13.AccumulatedPercentage, item.VariationPercentage);
            Assert.Equal(rn13.EffectiveTo, item.EffectiveTo);
        }

        if (result.Months.Count > 0)
        {
            Assert.Equal(IndexAccumulation.Ipca(market, from, to).EffectiveTo, result.EffectiveTo);
        }
    }

    [Fact]
    public void Periodo_de_varios_meses_devolve_um_item_por_mes_de_competencia_com_negativos_e_sem_parcial()
    {
        // Arrange: caso 12. Fatores 1,0067; 0,9932; 0,9964; 0,9971; 1,0059.
        var market = Create(Serie2022());
        var from = D("2022-06-15");
        var to = D("2022-10-10");

        // Act
        var result = IndexAccumulation.IpcaMonthly(market, from, to);

        // Assert
        Assert.Equal(
            [
                Item("2022-06-01", "2022-06-15", "2022-06-30", 0.67m),
                Item("2022-07-01", "2022-07-01", "2022-07-31", -0.68m),
                Item("2022-08-01", "2022-08-01", "2022-08-31", -0.36m),
                Item("2022-09-01", "2022-09-01", "2022-09-30", -0.29m),
                Item("2022-10-01", "2022-10-01", "2022-10-10", 0.59m)
            ],
            result.Months);
        Assert.Equal(D("2022-10-10"), result.EffectiveTo);
        AssertItemsMatchRn13(market, result, from, to);
    }

    [Fact]
    public void To_depois_do_ultimo_mes_publicado_deixa_os_meses_seguintes_fora_e_termina_no_ultimo_dia_dele()
    {
        // Arrange: caso 13a. Último publicado 11/2026; dezembro a fevereiro de 2027 ficam fora.
        var market = Create(Serie2026AteNovembro());
        var from = D("2026-08-20");
        var to = D("2027-02-10");

        // Act
        var result = IndexAccumulation.IpcaMonthly(market, from, to);

        // Assert
        Assert.Equal(
            [
                Item("2026-08-01", "2026-08-20", "2026-08-31", -0.32m),
                Item("2026-09-01", "2026-09-01", "2026-09-30", 0.82m),
                Item("2026-10-01", "2026-10-01", "2026-10-31", 0.14m),
                Item("2026-11-01", "2026-11-01", "2026-11-30", 0.36m)
            ],
            result.Months);
        Assert.Equal(D("2026-11-30"), result.EffectiveTo);
        AssertItemsMatchRn13(market, result, from, to);
    }

    [Fact]
    public void To_depois_do_ultimo_mes_publicado_na_serie_ate_setembro_termina_em_30_09()
    {
        // Arrange: caso 13b, o 17b da F12.
        var market = Create(Serie2026AteSetembro());
        var from = D("2026-08-20");
        var to = D("2026-11-26");

        // Act
        var result = IndexAccumulation.IpcaMonthly(market, from, to);

        // Assert
        Assert.Equal(
            [
                Item("2026-08-01", "2026-08-20", "2026-08-31", -0.32m),
                Item("2026-09-01", "2026-09-01", "2026-09-30", 0.82m)
            ],
            result.Months);
        Assert.Equal(D("2026-09-30"), result.EffectiveTo);
        AssertItemsMatchRn13(market, result, from, to);
    }

    [Fact]
    public void From_igual_a_to_devolve_um_item_com_a_variacao_do_mes()
    {
        // Arrange: no IPCA o período de um dia é o mês de competência (RN-13).
        var market = Create(Serie2026AteSetembro());
        var day = D("2026-09-15");

        // Act
        var result = IndexAccumulation.IpcaMonthly(market, day, day);

        // Assert
        Assert.Equal([Item("2026-09-01", "2026-09-15", "2026-09-15", 0.82m)], result.Months);
        Assert.Equal(day, result.EffectiveTo);
        AssertItemsMatchRn13(market, result, day, day);
    }

    [Fact]
    public void From_posterior_a_to_e_rejeitado_com_a_mensagem_de_datas_invertidas()
    {
        // Arrange
        var market = Create(Serie2026AteSetembro());

        // Act
        Action act = () => IndexAccumulation.IpcaMonthly(market, D("2026-09-16"), D("2026-09-15"));

        // Assert
        var exception = Assert.Throws<DomainException>(act);
        Assert.Equal("A data inicial não pode ser depois da data final.", exception.Message);
    }

    [Fact]
    public void Sem_nenhuma_cotacao_de_ipca_devolve_lista_vazia_com_effective_to_nulo()
    {
        // Arrange
        var market = Create();

        // Act
        var result = IndexAccumulation.IpcaMonthly(market, D("2026-06-10"), D("2026-09-20"));

        // Assert
        Assert.Empty(result.Months);
        Assert.Null(result.EffectiveTo);
    }

    [Fact]
    public void Mes_de_from_posterior_ao_ultimo_publicado_devolve_lista_vazia_com_effective_to_nulo()
    {
        // Arrange: último publicado 09/2026.
        var market = Create(Serie2026AteSetembro());

        // Act
        var result = IndexAccumulation.IpcaMonthly(market, D("2026-10-05"), D("2026-12-20"));

        // Assert
        Assert.Empty(result.Months);
        Assert.Null(result.EffectiveTo);
    }

    [Fact]
    public void Periodo_perto_de_date_only_max_value_devolve_lista_vazia_sem_estourar()
    {
        // Arrange: from + 120 meses passaria de DateOnly.MaxValue; o último publicado é 09/2026.
        var market = Create(Serie2026AteSetembro());

        // Act
        var result = IndexAccumulation.IpcaMonthly(market, D("9999-01-01"), D("9999-12-31"));

        // Assert
        Assert.Empty(result.Months);
        Assert.Null(result.EffectiveTo);
    }

    [Fact]
    public void Faltar_o_mes_de_from_antes_do_ultimo_publicado_e_lacuna()
    {
        // Arrange: agosto ausente, com setembro publicado.
        var rates = Serie2026AteSetembro().Where(r => r.ReferenceDate != D("2026-08-01")).ToArray();
        var market = Create(rates);

        // Act
        Action act = () => IndexAccumulation.IpcaMonthly(market, D("2026-08-10"), D("2026-09-20"));

        // Assert
        var exception = Assert.Throws<DomainException>(act);
        Assert.Equal("Não temos a inflação (IPCA) de agosto de 2026. Escolha outro período.", exception.Message);
    }

    [Fact]
    public void Faltar_um_mes_do_meio_antes_do_ultimo_publicado_e_lacuna_e_nunca_uma_lista_sem_o_mes()
    {
        // Arrange: julho ausente, com junho e setembro publicados.
        var rates = Serie2026AteSetembro().Where(r => r.ReferenceDate != D("2026-07-01")).ToArray();
        var market = Create(rates);

        // Act
        Action act = () => IndexAccumulation.IpcaMonthly(market, D("2026-06-10"), D("2026-09-20"));

        // Assert
        var exception = Assert.Throws<DomainException>(act);
        Assert.Equal("Não temos a inflação (IPCA) de julho de 2026. Escolha outro período.", exception.Message);
    }

    [Fact]
    public void Periodo_acima_de_120_meses_e_rejeitado()
    {
        // Arrange
        var market = Create(Serie2026AteSetembro());

        // Act
        Action act = () => IndexAccumulation.IpcaMonthly(market, D("2016-12-15"), D("2026-12-16"));

        // Assert
        var exception = Assert.Throws<DomainException>(act);
        Assert.Contains("10 anos", exception.Message);
    }

    [Fact]
    public void Taxa_extrema_num_item_estoura_com_excecao_de_dominio_e_nao_com_overflow()
    {
        // Arrange: com decimal.MaxValue de variação, o fator do mês não cabe no decimal.
        var market = Create(StoredIpca("2026-09-01", decimal.MaxValue));

        // Act
        Action act = () => IndexAccumulation.IpcaMonthly(market, D("2026-09-01"), D("2026-09-30"));

        // Assert
        var exception = Assert.Throws<DomainException>(act);
        Assert.Equal("O resultado é grande demais para ser calculado.", exception.Message);
    }
}
