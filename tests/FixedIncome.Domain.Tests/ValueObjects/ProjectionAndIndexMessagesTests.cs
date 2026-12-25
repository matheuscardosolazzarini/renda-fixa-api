using FixedIncome.Domain.Common;
using FixedIncome.Domain.Entities;
using FixedIncome.Domain.Enums;
using FixedIncome.Domain.Tests.TestData;
using FixedIncome.Domain.ValueObjects;

namespace FixedIncome.Domain.Tests.ValueObjects;

// F16, tabelas B, C e E: texto para a pessoa, campos e detalhe para o log.
public class ProjectionAndIndexMessagesTests
{
    [Fact]
    public void Cdi_ausente_na_projecao_sugere_data_ate_o_dia_que_falta()
    {
        // Arrange
        var market = TestMarket.Create();

        // Act
        var exception = ProjectionError(IndexType.Cdi, "2026-09-14", "2026-09-16", market);

        // Assert
        AssertError(exception, "Não temos a cotação do CDI de 14/09/2026. Escolha uma data até esse dia.",
            "Cotação de CDI ausente para 2026-09-14.");
        Assert.True(exception.IsMissingRate);
    }

    // B2: a data sugerida é o dia 1 do mês que falta, mas nunca anterior ao depósito.
    [Theory]
    [InlineData("2026-01-15", "2026-03-16", "2026-02-01", "fevereiro de 2026", "01/02/2026", "2026-02")]
    [InlineData("2026-04-15", "2026-05-15", "2026-04-01", "abril de 2026", "15/04/2026", "2026-04")]
    public void Ipca_ausente_no_meio_da_serie_sugere_data_nunca_anterior_ao_deposito(
        string deposit, string reference, string missing, string month, string suggested, string isoMonth)
    {
        // Arrange
        var rates = new[] { "2026-01-01", "2026-02-01", "2026-03-01", "2026-04-01", "2026-05-01" }
            .Where(m => m != missing)
            .Select(m => TestMarket.Ipca(m, 0.5m))
            .ToArray();
        var market = TestMarket.Create(rates);

        // Act
        var exception = ProjectionError(IndexType.Ipca, deposit, reference, market);

        // Assert
        AssertError(exception, $"Não temos a inflação (IPCA) de {month}. Escolha uma data até {suggested}.",
            $"Cotação de IPCA ausente para {isoMonth}.");
        Assert.True(exception.IsMissingRate);
    }

    [Fact]
    public void Sem_nenhum_ipca_a_projecao_pede_para_tentar_mais_tarde()
    {
        // Arrange
        var market = TestMarket.Create();

        // Act
        var exception = ProjectionError(IndexType.Ipca, "2026-01-15", "2026-03-16", market);

        // Assert
        AssertError(exception, "Ainda não temos a inflação (IPCA). Tente de novo mais tarde.",
            "Não há cotação de IPCA publicada para estimar a projeção.");
        Assert.True(exception.IsMissingRate);
    }

    [Fact]
    public void Janela_incompleta_do_ipca_cita_o_primeiro_mes_que_falta()
    {
        // Arrange
        var market = TestMarket.Create(new DateOnly(2026, 3, 10), TestMarket.Ipca("2026-01-01", 0.5m));

        // Act
        var exception = ProjectionError(IndexType.Ipca, "2026-02-02", "2026-03-10", market);

        // Assert
        AssertError(exception,
            "Para estimar a inflação (IPCA) que ainda não saiu, precisamos dos últimos 12 meses, e falta a de "
            + "fevereiro de 2025.",
            "A projeção futura do IPCA exige os 12 meses de 2025-02 a 2026-01; há 1, falta 2025-02.");
        Assert.True(exception.IsMissingRate);
    }

    [Fact]
    public void Data_anterior_ao_deposito_cita_o_dia_do_deposito()
    {
        // Act
        var exception = ProjectionError(IndexType.PreFixed, "2026-04-15", "2026-04-14", TestMarket.Create());

        // Assert
        AssertError(exception,
            "A data escolhida é anterior ao depósito, feito em 15/04/2026. Escolha uma data a partir desse dia.",
            null, "referenceDate");
    }

    // O calendário de teste cobre 2020 a 2030 e o fim é exclusivo.
    [Fact]
    public void Data_alem_do_calendario_aponta_a_data_de_referencia_e_o_primeiro_dia_seguinte_ainda_vale()
    {
        // Arrange
        var market = TestMarket.Create();

        // Act
        var accepted = Project(IndexType.PreFixed, "2026-01-15", "2031-01-01", market);
        var exception = ProjectionError(IndexType.PreFixed, "2026-01-15", "2031-01-02", market);

        // Assert
        Assert.True(accepted.GrossAmount > 1_000m);
        AssertError(exception, "Só calculamos datas entre 01/01/2020 e 31/12/2030. Escolha outra data.",
            "Data 2031-01-02 fora do período coberto pelo calendário (2020-01-01 a 2030-12-31).", "referenceDate");
    }

    [Fact]
    public void Estouro_numerico_diz_que_o_resultado_e_grande_demais()
    {
        // Act
        var exception = Assert.Throws<DomainException>(() => IndexAccumulation.CdiFactor([decimal.MaxValue], 100m));

        // Assert
        AssertError(exception, "O resultado é grande demais para ser calculado.",
            "O fator de crescimento está fora do intervalo representável.");
    }

    [Fact]
    public void Calendario_sem_feriado_pede_para_tentar_mais_tarde()
    {
        // Act
        var exception = Assert.Throws<DomainException>(() => new BusinessDayCalendar([]));

        // Assert
        AssertError(exception,
            "Não conseguimos concluir agora, porque falta o calendário de feriados. Tente de novo mais tarde.",
            "O calendário precisa de ao menos um feriado para definir o período coberto.");
    }

    [Fact]
    public void Periodo_vazio_do_cdi_pede_data_final_depois_da_inicial()
    {
        // Act
        var exception = Assert.Throws<DomainException>(
            () => IndexAccumulation.Cdi(TestMarket.Create(), Date("2026-09-14"), Date("2026-09-14")));

        // Assert
        AssertError(exception, "No CDI, a data final precisa ser depois da data inicial.",
            "O período de 2026-09-14 a 2026-09-14 está vazio: no CDI a data final não entra no acumulado, "
            + "então to precisa ser posterior a from.",
            "from", "to");
    }

    [Fact]
    public void Periodo_longo_demais_cita_o_limite_em_dias_brasileiros()
    {
        // Act
        var exception = Assert.Throws<DomainException>(() => IndexAccumulation.EnsureMonthlyPeriod(
            IndexType.Cdi, Date("2016-12-15"), Date("2026-12-16")));

        // Assert
        AssertError(exception,
            "O período pode ter no máximo 10 anos. Começando em 15/12/2016, a data final vai até 15/12/2026.",
            "O período não pode passar de 120 meses: com início em 2016-12-15, a data final vai até 2026-12-15.",
            "from", "to");
    }

    // Test 12: from antes do início da série, com cotação posterior, sem nenhuma, e período inteiro antes.
    [Theory]
    [InlineData("2019-12-31", "2026-10-01", true)]
    [InlineData("2019-12-31", "2026-10-01", false)]
    [InlineData("2019-03-01", "2019-06-01", true)]
    public void Cdi_antes_do_inicio_da_serie_cita_o_mes_inicial(string from, string to, bool hasRate)
    {
        // Arrange
        var market = TestMarket.Create(hasRate ? [TestMarket.Cdi("2026-09-14", 0.05m)] : []);

        // Act
        var exception = Assert.Throws<DomainException>(() => IndexAccumulation.Cdi(market, Date(from), Date(to)));

        // Assert
        Assert.Equal("Só temos o CDI a partir de janeiro de 2020.", exception.Message);
        Assert.Equal(["from"], exception.Fields);
        Assert.NotNull(exception.Detail);
    }

    [Fact]
    public void Cdi_mensal_antes_do_inicio_da_serie_leva_a_data_ao_detalhe()
    {
        // Arrange
        var market = TestMarket.Create(TestMarket.Cdi("2026-09-14", 0.05m));

        // Act
        var exception = Assert.Throws<DomainException>(
            () => IndexAccumulation.CdiMonthly(market, Date("2019-12-31"), Date("2026-10-01")));

        // Assert
        AssertError(exception, "Só temos o CDI a partir de janeiro de 2020.",
            "Data 2019-12-31 fora do período coberto pelo calendário (2020-01-01 a 2030-12-31).", "from");
    }

    [Fact]
    public void Cdi_a_partir_do_primeiro_dia_da_serie_fala_da_cotacao_que_falta()
    {
        // Arrange
        var market = TestMarket.Create(TestMarket.Cdi("2026-09-14", 0.05m));

        // Act
        var exception = Assert.Throws<DomainException>(
            () => IndexAccumulation.Cdi(market, Date("2020-01-01"), Date("2026-09-15")));

        // Assert: 01/01/2020 é feriado, então o primeiro dia útil é 02/01.
        AssertError(exception, "Não temos a cotação do CDI de 02/01/2020. Escolha outro período.",
            "Cotação de CDI ausente para 2020-01-02.");
    }

    [Theory]
    [InlineData("2019-12-31", "2026-03-31", true)]
    [InlineData("2019-12-31", "2026-03-31", false)]
    [InlineData("2019-03-01", "2019-06-01", true)]
    public void Ipca_antes_do_inicio_da_serie_cita_o_mes_inicial(string from, string to, bool hasRate)
    {
        // Arrange
        var market = TestMarket.Create(hasRate ? [TestMarket.Ipca("2026-01-01", 0.5m)] : []);

        // Act
        var accumulated = Assert.Throws<DomainException>(
            () => IndexAccumulation.Ipca(market, Date(from), Date(to)));

        // Assert
        Assert.Equal("Só temos a inflação (IPCA) a partir de janeiro de 2020.", accumulated.Message);
        Assert.Equal(["from"], accumulated.Fields);
        Assert.NotNull(accumulated.Detail);
    }

    [Fact]
    public void Ipca_a_partir_do_primeiro_dia_da_serie_fala_do_mes_que_falta()
    {
        // Arrange
        var market = TestMarket.Create(TestMarket.Ipca("2026-01-01", 0.5m));

        // Act
        var exception = Assert.Throws<DomainException>(
            () => IndexAccumulation.Ipca(market, Date("2020-01-01"), Date("2026-01-31")));

        // Assert
        AssertError(exception, "Não temos a inflação (IPCA) de janeiro de 2020. Escolha outro período.",
            "Cotação de IPCA ausente para 2020-01.");
    }

    // C10: o último dia incluído é o anterior a to.
    [Theory]
    [InlineData("2020-01-01", "2020-01-02", "Não há cotação do CDI em 01/01/2020. Escolha outro período.")]
    [InlineData("2026-09-12", "2026-09-13", "Não há cotação do CDI em 12/09/2026. Escolha outro período.")]
    [InlineData("2026-09-12", "2026-09-14", "Não há cotação do CDI entre 12/09/2026 e 13/09/2026. Escolha outro período.")]
    [InlineData("2026-10-10", "2026-10-20", "Não há cotação do CDI entre 10/10/2026 e 19/10/2026. Escolha outro período.")]
    public void Periodo_sem_cotacao_de_cdi_cita_o_ultimo_dia_incluido(string from, string to, string message)
    {
        // Arrange
        var market = TestMarket.Create(TestMarket.Cdi("2026-09-14", 0.05m));

        // Act
        var exception = Assert.Throws<DomainException>(() => IndexAccumulation.Cdi(market, Date(from), Date(to)));

        // Assert
        AssertError(exception, message,
            $"Não há cotação de CDI publicada no período de {from} a {to}.", "from", "to");
    }

    [Theory]
    [InlineData("2026-03-05", "2026-03-05", "Ainda não temos a inflação (IPCA) de março de 2026. Escolha outro período.")]
    [InlineData("2026-03-01", "2026-03-31", "Ainda não temos a inflação (IPCA) de março de 2026. Escolha outro período.")]
    [InlineData("2026-03-01", "2026-04-30",
        "Ainda não temos a inflação (IPCA) entre 01/03/2026 e 30/04/2026. Escolha outro período.")]
    public void Periodo_sem_ipca_publicado_cita_o_mes_ou_as_datas(string from, string to, string message)
    {
        // Arrange
        var market = TestMarket.Create(TestMarket.Ipca("2026-01-01", 0.5m));

        // Act
        var exception = Assert.Throws<DomainException>(() => IndexAccumulation.Ipca(market, Date(from), Date(to)));

        // Assert
        AssertError(exception, message,
            $"Não há cotação de IPCA publicada no período de {from} a {to}.", "from", "to");
    }

    [Theory]
    [InlineData(IndexType.Cdi, "2026-09-01", "2026-10-01",
        "Ainda não temos cotações do CDI. Tente de novo mais tarde.", "CDI")]
    [InlineData(IndexType.Cdi, "2020-01-01", "2020-02-01",
        "Ainda não temos cotações do CDI. Tente de novo mais tarde.", "CDI")]
    [InlineData(IndexType.Ipca, "2026-09-01", "2026-10-01",
        "Ainda não temos a inflação (IPCA). Tente de novo mais tarde.", "IPCA")]
    [InlineData(IndexType.Ipca, "2020-01-01", "2020-02-01",
        "Ainda não temos a inflação (IPCA). Tente de novo mais tarde.", "IPCA")]
    public void Banco_sem_cotacao_do_indexador_pede_para_tentar_mais_tarde(
        IndexType indexType, string from, string to, string message, string name)
    {
        // Arrange
        var market = TestMarket.Create();

        // Act
        var exception = Assert.Throws<DomainException>(() => indexType == IndexType.Cdi
            ? IndexAccumulation.Cdi(market, Date(from), Date(to))
            : IndexAccumulation.Ipca(market, Date(from), Date(to)));

        // Assert
        AssertError(exception, message,
            $"Não há cotação de {name} publicada no período de {from} a {to}.");
    }

    [Fact]
    public void Deposito_sem_investimento_diz_que_ele_e_obrigatorio()
    {
        // Act
        var exception = Assert.Throws<DomainException>(() => new Position(null!, 100m, Date("2026-01-15")));

        // Assert
        AssertError(exception, "O investimento é obrigatório.", null);
    }

    private static DateOnly Date(string value) => DateOnly.Parse(value);

    private static PositionProjection Project(IndexType indexType, string deposit, string reference, MarketData market)
    {
        var asset = new FixedIncomeAsset(
            TestOwner.Id,
            "CDB", "Banco X", AssetType.Cdb, indexType, indexType == IndexType.Cdi ? 100m : 10m,
            Date("2025-01-02"), Date("2035-01-02"));
        var position = new Position(asset, 1_000m, Date(deposit));

        return position.Project(asset, Date(reference), market);
    }

    private static DomainException ProjectionError(
        IndexType indexType, string deposit, string reference, MarketData market) =>
        Assert.Throws<DomainException>(() => Project(indexType, deposit, reference, market));

    private static void AssertError(DomainException exception, string message, string? detail, params string[] fields)
    {
        Assert.Equal(message, exception.Message);
        Assert.Equal(detail, exception.Detail);
        Assert.Equal(fields, exception.Fields);
    }
}
