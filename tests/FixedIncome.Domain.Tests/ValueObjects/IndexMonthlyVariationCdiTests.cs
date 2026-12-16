using FixedIncome.Domain.Common;
using FixedIncome.Domain.Entities;
using FixedIncome.Domain.ValueObjects;
using static FixedIncome.Domain.Tests.TestData.TestMarket;

namespace FixedIncome.Domain.Tests.ValueObjects;

// Variação mensal do CDI (RN-20). Valores esperados dos casos 1 a 6 e R da seção "Casos de
// referência" de docs/SPEC-F15-EXECUCAO.md, calculados à mão pelo especialista, com o IsPartial
// pela variação (D-4).
public class IndexMonthlyVariationCdiTests
{
    private static readonly BusinessDayCalendar Calendar = new(TestData.AnbimaHolidays.All());

    private static DateOnly D(string date) => DateOnly.Parse(date);

    // Taxa em % ao dia de cada mês do stub sintético da spec.
    private static decimal SyntheticRate(DateOnly day) => day.Month switch
    {
        8 => 0.04m,
        9 => 0.05m,
        10 => 0.06m,
        11 => 0.03m,
        _ => 0.02m
    };

    // Um dia útil por cotação, de 03/08/2026 até last, inclusive.
    private static IndexRate[] Series(string last)
    {
        var rates = new List<IndexRate>();
        for (var day = D("2026-08-03"); day <= D(last); day = day.AddDays(1))
        {
            if (Calendar.IsBusinessDay(day))
            {
                rates.Add(Cdi(day.ToString("yyyy-MM-dd"), SyntheticRate(day)));
            }
        }

        return rates.ToArray();
    }

    // S1: última cotação em 14/12/2026, corte em 15/12.
    private static MarketData S1() => Create(Series("2026-12-14"));

    // S2: última cotação na sexta 30/10/2026, corte em 03/11 (02/11 é feriado).
    private static MarketData S2() => Create(Series("2026-10-30"));

    // S3: última cotação na segunda 30/11/2026, corte em 01/12.
    private static MarketData S3() => Create(Series("2026-11-30"));

    // SR: série 12 do SGS, 0,051660 até 16/09 e 0,050788 depois, até 05/11/2026.
    private static MarketData SR()
    {
        var rates = new List<IndexRate>();
        for (var day = D("2026-09-01"); day <= D("2026-11-05"); day = day.AddDays(1))
        {
            if (Calendar.IsBusinessDay(day))
            {
                var value = day <= D("2026-09-16") ? 0.051660m : 0.050788m;
                rates.Add(Cdi(day.ToString("yyyy-MM-dd"), value));
            }
        }

        return Create(rates.ToArray());
    }

    private static IndexMonthlyItem Item(
        string month, string from, string effectiveTo, decimal percentage, bool isPartial) =>
        new(D(month), D(from), D(effectiveTo), percentage, isPartial);

    // Cada item é a RN-13 com as datas dele (D-1) e a resposta traz o effectiveTo da RN-13 para o
    // período pedido (D-5). Não confere a composição dos itens com o acumulado do período.
    private static void AssertItemsMatchRn13(
        MarketData market, IndexMonthlyVariation result, DateOnly from, DateOnly to)
    {
        foreach (var item in result.Months)
        {
            var rn13 = IndexAccumulation.Cdi(market, item.From, item.EffectiveTo);

            Assert.Equal(rn13.AccumulatedPercentage, item.VariationPercentage);
            Assert.Equal(rn13.EffectiveTo, item.EffectiveTo);
        }

        if (result.Months.Count > 0)
        {
            Assert.Equal(IndexAccumulation.Cdi(market, from, to).EffectiveTo, result.EffectiveTo);
        }
    }

    [Fact]
    public void Dois_meses_cheios_devolvem_dois_itens_nao_parciais_de_dia_1_a_dia_1()
    {
        // Arrange: caso 1. Setembro 21 dias úteis a 0,05 (1,055267), outubro 21 a 0,06 (1,267589).
        var market = S1();
        var from = D("2026-09-01");
        var to = D("2026-11-01");

        // Act
        var result = IndexAccumulation.CdiMonthly(market, from, to);

        // Assert
        Assert.Equal(
            [
                Item("2026-09-01", "2026-09-01", "2026-10-01", 1.055267m, false),
                Item("2026-10-01", "2026-10-01", "2026-11-01", 1.267589m, false)
            ],
            result.Months);
        Assert.Equal(D("2026-11-01"), result.EffectiveTo);
        AssertItemsMatchRn13(market, result, from, to);
    }

    [Fact]
    public void Dois_meses_cheios_com_a_serie_real_do_sgs_devolvem_setembro_e_outubro_da_calculadora()
    {
        // Arrange: caso 1-real. Setembro 1,081673 (Calculadora do Cidadão, caso 14 da F12) e outubro
        // 1,071982 (conferido pelo Matheus em 15/12/2026).
        var market = SR();
        var from = D("2026-09-01");
        var to = D("2026-11-01");

        // Act
        var result = IndexAccumulation.CdiMonthly(market, from, to);

        // Assert
        Assert.Equal(
            [
                Item("2026-09-01", "2026-09-01", "2026-10-01", 1.081673m, false),
                Item("2026-10-01", "2026-10-01", "2026-11-01", 1.071982m, false)
            ],
            result.Months);
        Assert.Equal(D("2026-11-01"), result.EffectiveTo);
        AssertItemsMatchRn13(market, result, from, to);
    }

    [Fact]
    public void Outubro_de_2026_real_devolve_um_item_de_1_071982_nao_parcial()
    {
        // Arrange: caso R. 21 dias úteis a 0,050788, fator 1,01071982; SGS 4391 mostra 1,07.
        var market = SR();
        var from = D("2026-10-01");
        var to = D("2026-11-01");

        // Act
        var result = IndexAccumulation.CdiMonthly(market, from, to);

        // Assert
        Assert.Equal([Item("2026-10-01", "2026-10-01", "2026-11-01", 1.071982m, false)], result.Months);
        Assert.Equal(D("2026-11-01"), result.EffectiveTo);
        AssertItemsMatchRn13(market, result, from, to);
    }

    [Fact]
    public void Periodo_no_meio_do_mes_nas_duas_pontas_corta_o_primeiro_e_o_ultimo_item_e_os_marca_parciais()
    {
        // Arrange: caso 2. Agosto de 17/08 (11 dias úteis), setembro cheio e outubro até 16/10
        // (10 dias úteis, exclusivo).
        var market = S1();
        var from = D("2026-08-17");
        var to = D("2026-10-16");

        // Act
        var result = IndexAccumulation.CdiMonthly(market, from, to);

        // Assert
        Assert.Equal(
            [
                Item("2026-08-01", "2026-08-17", "2026-09-01", 0.440881m, true),
                Item("2026-09-01", "2026-09-01", "2026-10-01", 1.055267m, false),
                Item("2026-10-01", "2026-10-01", "2026-10-16", 0.601623m, true)
            ],
            result.Months);
        Assert.Equal(D("2026-10-16"), result.EffectiveTo);
        AssertItemsMatchRn13(market, result, from, to);
    }

    [Theory]
    [InlineData("2026-11-01", 0.571542, false)] // domingo, dia 1: não deixa dia útil de fora
    [InlineData("2026-11-03", 0.571542, false)] // primeiro dia útil (02/11 é feriado): mesma variação
    [InlineData("2026-11-04", 0.541379, true)]  // segundo dia útil: 03/11 fica de fora
    public void Inicio_em_novembro_so_e_parcial_quando_deixa_dia_util_de_fora(
        string from, double expectedPercentage, bool expectedIsPartial)
    {
        // Arrange: caso 3. Novembro tem 19 dias úteis; a partir de 04/11 são 18.
        var market = S1();
        var requestedFrom = D(from);
        var to = D("2026-12-01");

        // Act
        var result = IndexAccumulation.CdiMonthly(market, requestedFrom, to);

        // Assert
        Assert.Equal(
            [Item("2026-11-01", from, "2026-12-01", (decimal)expectedPercentage, expectedIsPartial)],
            result.Months);
        Assert.Equal(D("2026-12-01"), result.EffectiveTo);
        AssertItemsMatchRn13(market, result, requestedFrom, to);
    }

    [Theory]
    [InlineData("2026-10-30", 1.206865, true)]  // sexta, último dia útil: o fim é exclusivo e deixa o dia de fora
    [InlineData("2026-10-31", 1.267589, false)] // sábado: nenhum dia útil de fora
    [InlineData("2026-11-01", 1.267589, false)] // dia 1 do mês seguinte: o mês inteiro
    public void Fim_em_outubro_so_e_parcial_quando_deixa_dia_util_de_fora(
        string to, double expectedPercentage, bool expectedIsPartial)
    {
        // Arrange: caso 4. Outubro tem 21 dias úteis; até 30/10 (exclusivo) são 20.
        var market = S1();
        var from = D("2026-10-01");
        var requestedTo = D(to);

        // Act
        var result = IndexAccumulation.CdiMonthly(market, from, requestedTo);

        // Assert
        Assert.Equal(
            [Item("2026-10-01", "2026-10-01", to, (decimal)expectedPercentage, expectedIsPartial)],
            result.Months);
        Assert.Equal(requestedTo, result.EffectiveTo);
        AssertItemsMatchRn13(market, result, from, requestedTo);
    }

    [Fact]
    public void Mes_corrente_incompleto_termina_no_dia_util_seguinte_a_ultima_cotacao_e_e_parcial()
    {
        // Arrange: caso 5. Última cotação 14/12, corte 15/12; janeiro de 2027 fica fora.
        var market = S1();
        var from = D("2026-11-01");
        var to = D("2027-01-20");

        // Act
        var result = IndexAccumulation.CdiMonthly(market, from, to);

        // Assert
        Assert.Equal(
            [
                Item("2026-11-01", "2026-11-01", "2026-12-01", 0.571542m, false),
                Item("2026-12-01", "2026-12-01", "2026-12-15", 0.200180m, true)
            ],
            result.Months);
        Assert.Equal(D("2026-12-15"), result.EffectiveTo);
        AssertItemsMatchRn13(market, result, from, to);
    }

    [Fact]
    public void Corte_no_dia_1_nao_gera_item_para_o_mes_do_corte()
    {
        // Arrange: caso 5-bis. Última cotação 30/11, corte 01/12: dezembro não gera pedaço (D-2).
        var market = S3();
        var from = D("2026-11-01");
        var to = D("2027-01-20");

        // Act
        var result = IndexAccumulation.CdiMonthly(market, from, to);

        // Assert
        Assert.Equal([Item("2026-11-01", "2026-11-01", "2026-12-01", 0.571542m, false)], result.Months);
        Assert.Equal(D("2026-12-01"), result.EffectiveTo);
        AssertItemsMatchRn13(market, result, from, to);
    }

    [Fact]
    public void Ultima_cotacao_na_sexta_30_10_omite_novembro_e_o_effective_to_vai_ao_corte()
    {
        // Arrange: caso 6. Corte 03/11: o pedaço de novembro [01/11, 03/11) não tem dia útil
        // (01/11 domingo, 02/11 feriado), então não vira item (D-3); o effectiveTo da resposta é o do
        // corte, posterior ao fim do último item (D-5).
        var market = S2();
        var from = D("2026-10-01");
        var to = D("2026-12-31");

        // Act
        var result = IndexAccumulation.CdiMonthly(market, from, to);

        // Assert
        Assert.Equal([Item("2026-10-01", "2026-10-01", "2026-11-01", 1.267589m, false)], result.Months);
        Assert.Equal(D("2026-11-03"), result.EffectiveTo);
        AssertItemsMatchRn13(market, result, from, to);
    }

    [Fact]
    public void Corte_antes_do_primeiro_dia_util_do_mes_omite_o_mes_e_mantem_o_inicio_parcial_do_anterior()
    {
        // Arrange: teste 7, corte. Outubro de 15/10 a 01/11 (12 dias úteis, 9 de fora); novembro omitido.
        var market = S2();
        var from = D("2026-10-15");
        var to = D("2026-11-30");

        // Act
        var result = IndexAccumulation.CdiMonthly(market, from, to);

        // Assert
        // 12 dias úteis a 0,06: fator 1,00722381.
        Assert.Equal([Item("2026-10-01", "2026-10-15", "2026-11-01", 0.722381m, true)], result.Months);
        Assert.Equal(D("2026-11-03"), result.EffectiveTo);
        AssertItemsMatchRn13(market, result, from, to);
    }

    [Fact]
    public void Mes_so_cortado_nas_duas_pontas_devolve_um_item_parcial_do_from_ao_to()
    {
        // Arrange: outubro de 15/10 a 20/10 (exclusivo): dias úteis 15, 16 e 19 a 0,06.
        var market = S1();
        var from = D("2026-10-15");
        var to = D("2026-10-20");

        // Act
        var result = IndexAccumulation.CdiMonthly(market, from, to);

        // Assert: 1,0006 ao cubo = 1,00180108.
        Assert.Equal([Item("2026-10-01", "2026-10-15", "2026-10-20", 0.180108m, true)], result.Months);
        Assert.Equal(D("2026-10-20"), result.EffectiveTo);
        AssertItemsMatchRn13(market, result, from, to);
    }

    [Fact]
    public void From_no_ultimo_fim_de_semana_do_mes_nao_gera_item_para_esse_mes()
    {
        // Arrange: teste 7, from. 31/10/2026 é sábado: o pedaço [31/10, 01/11) não tem dia útil.
        var market = S1();
        var from = D("2026-10-31");
        var to = D("2026-12-01");

        // Act
        var result = IndexAccumulation.CdiMonthly(market, from, to);

        // Assert
        Assert.Equal([Item("2026-11-01", "2026-11-01", "2026-12-01", 0.571542m, false)], result.Months);
        Assert.Equal(D("2026-12-01"), result.EffectiveTo);
        AssertItemsMatchRn13(market, result, from, to);
    }

    [Fact]
    public void To_antes_do_primeiro_dia_util_do_mes_nao_gera_item_para_esse_mes()
    {
        // Arrange: teste 7, to. [01/11, 03/11) não tem dia útil; o effectiveTo da resposta é o to.
        var market = S1();
        var from = D("2026-10-01");
        var to = D("2026-11-03");

        // Act
        var result = IndexAccumulation.CdiMonthly(market, from, to);

        // Assert
        Assert.Equal([Item("2026-10-01", "2026-10-01", "2026-11-01", 1.267589m, false)], result.Months);
        Assert.Equal(D("2026-11-03"), result.EffectiveTo);
        AssertItemsMatchRn13(market, result, from, to);
    }

    [Fact]
    public void Sem_nenhuma_cotacao_devolve_lista_vazia_sem_consultar_o_calendario()
    {
        // Arrange: from de 2019 está fora da cobertura do calendário (2020 a 2030); se o calendário
        // fosse consultado, seria erro.
        var market = Create();

        // Act
        var result = IndexAccumulation.CdiMonthly(market, D("2019-12-02"), D("2026-11-19"));

        // Assert
        Assert.Empty(result.Months);
        Assert.Null(result.EffectiveTo);
    }

    [Theory]
    [InlineData("2026-12-15", "2027-01-20")] // from no dia do corte
    [InlineData("2026-12-16", "2027-01-20")] // from depois do corte
    public void From_a_partir_do_corte_devolve_lista_vazia_com_effective_to_nulo(string from, string to)
    {
        // Arrange: última cotação 14/12, corte 15/12.
        var market = S1();

        // Act
        var result = IndexAccumulation.CdiMonthly(market, D(from), D(to));

        // Assert
        Assert.Empty(result.Months);
        Assert.Null(result.EffectiveTo);
    }

    [Fact]
    public void Periodo_perto_de_date_only_max_value_devolve_lista_vazia_sem_estourar()
    {
        // Arrange: from + 120 meses passaria de DateOnly.MaxValue; o corte (15/12/2026) fica muito antes.
        var market = S1();

        // Act
        var result = IndexAccumulation.CdiMonthly(market, D("9999-01-01"), D("9999-12-31"));

        // Assert
        Assert.Empty(result.Months);
        Assert.Null(result.EffectiveTo);
    }

    [Fact]
    public void Periodo_so_de_fim_de_semana_devolve_lista_vazia_com_effective_to_nulo()
    {
        // Arrange: 21 e 22/11/2026 são sábado e domingo.
        var market = S1();

        // Act
        var result = IndexAccumulation.CdiMonthly(market, D("2026-11-21"), D("2026-11-22"));

        // Assert
        Assert.Empty(result.Months);
        Assert.Null(result.EffectiveTo);
    }

    [Fact]
    public void From_igual_a_to_e_rejeitado_com_a_mensagem_de_periodo_vazio_do_cdi()
    {
        // Arrange
        var market = S1();

        // Act
        Action act = () => IndexAccumulation.CdiMonthly(market, D("2026-11-17"), D("2026-11-17"));

        // Assert
        var exception = Assert.Throws<DomainException>(act);
        Assert.Equal(
            "O período de 2026-11-17 a 2026-11-17 está vazio: no CDI a data final não entra no "
            + "acumulado, então to precisa ser posterior a from.",
            exception.Message);
    }

    [Fact]
    public void From_igual_a_to_sem_nenhuma_cotacao_tambem_e_rejeitado()
    {
        // Arrange: a validação do período vem antes de olhar a série.
        var market = Create();

        // Act
        Action act = () => IndexAccumulation.CdiMonthly(market, D("2026-11-17"), D("2026-11-17"));

        // Assert
        var exception = Assert.Throws<DomainException>(act);
        Assert.StartsWith("O período de 2026-11-17 a 2026-11-17 está vazio", exception.Message);
    }

    [Fact]
    public void From_posterior_a_to_e_rejeitado_com_a_mensagem_de_datas_invertidas()
    {
        // Arrange
        var market = S1();

        // Act
        Action act = () => IndexAccumulation.CdiMonthly(market, D("2026-11-18"), D("2026-11-17"));

        // Assert
        var exception = Assert.Throws<DomainException>(act);
        Assert.Equal("A data inicial não pode ser posterior à data final.", exception.Message);
    }

    [Fact]
    public void Dia_sem_cotacao_antes_da_ultima_e_lacuna_e_recusa_a_resposta_toda()
    {
        // Arrange: falta 15/09, anterior à última cotação (14/12).
        var rates = Series("2026-12-14").Where(r => r.ReferenceDate != D("2026-09-15")).ToArray();
        var market = Create(rates);

        // Act
        Action act = () => IndexAccumulation.CdiMonthly(market, D("2026-09-01"), D("2026-11-01"));

        // Assert
        var exception = Assert.Throws<DomainException>(act);
        Assert.Equal("Cotação de CDI ausente para 2026-09-15.", exception.Message);
    }

    [Fact]
    public void Mes_do_meio_inteiro_sem_cotacao_e_lacuna_e_nunca_uma_lista_sem_o_mes()
    {
        // Arrange: setembro inteiro ausente, com cotações antes (agosto) e depois (outubro e novembro).
        var rates = Series("2026-11-30").Where(r => r.ReferenceDate.Month != 9).ToArray();
        var market = Create(rates);

        // Act
        Action act = () => IndexAccumulation.CdiMonthly(market, D("2026-08-01"), D("2026-11-15"));

        // Assert
        var exception = Assert.Throws<DomainException>(act);
        Assert.Equal("Cotação de CDI ausente para 2026-09-01.", exception.Message);
    }

    [Fact]
    public void From_fora_da_cobertura_do_calendario_havendo_cotacao_e_rejeitado()
    {
        // Arrange: o calendário dos testes cobre 2020 a 2030 (RN-08).
        var market = S1();

        // Act
        Action act = () => IndexAccumulation.CdiMonthly(market, D("2019-12-02"), D("2026-12-01"));

        // Assert
        var exception = Assert.Throws<DomainException>(act);
        Assert.Contains("fora do período coberto pelo calendário", exception.Message);
    }

    [Fact]
    public void Periodo_acima_de_120_meses_e_rejeitado()
    {
        // Arrange: a conta usa as datas pedidas, não o corte pela última cotação.
        var market = S1();

        // Act
        Action act = () => IndexAccumulation.CdiMonthly(market, D("2016-12-15"), D("2026-12-16"));

        // Assert
        var exception = Assert.Throws<DomainException>(act);
        Assert.Contains("120 meses", exception.Message);
    }

    [Fact]
    public void Taxa_extrema_num_item_estoura_com_excecao_de_dominio_e_nao_com_overflow()
    {
        // Arrange: com 1e27 % ao dia, o fator do primeiro dia já passa do limite do decimal.
        var rates = new List<IndexRate>();
        for (var day = D("2026-09-01"); day <= D("2026-09-30"); day = day.AddDays(1))
        {
            if (Calendar.IsBusinessDay(day))
            {
                rates.Add(Cdi(day.ToString("yyyy-MM-dd"), 1_000_000_000_000_000_000_000_000_000m));
            }
        }

        var market = Create(rates.ToArray());

        // Act
        Action act = () => IndexAccumulation.CdiMonthly(market, D("2026-09-01"), D("2026-10-01"));

        // Assert
        var exception = Assert.Throws<DomainException>(act);
        Assert.Equal("O fator de crescimento está fora do intervalo representável.", exception.Message);
    }
}
