using FixedIncome.Domain.Common;
using FixedIncome.Domain.Entities;
using FixedIncome.Domain.Enums;

namespace FixedIncome.Domain.ValueObjects;

// Resultado da variação acumulada (RN-13): o percentual com 6 casas e o fim efetivamente coberto,
// anterior ao pedido quando o período passa da última cotação publicada.
public readonly record struct IndexAccumulationResult(decimal AccumulatedPercentage, DateOnly EffectiveTo);

// Acumulação de índices. O produtório do CDI da RN-09 (CdiFactor) é compartilhado pela projeção,
// que resolve lacuna e projeção dia a dia com o percentual do título, e pela variação acumulada da
// RN-13 (Cdi e Ipca), que usa percentual 100. CdiFactor não sabe de lacuna nem de projeção: recebe
// as taxas diárias já resolvidas.
public static class IndexAccumulation
{
    private const decimal CdiScale = 10_000_000_000_000_000m; // 16 casas

    // Limite do período da variação mensal (RN-20, D-6), contado pelas datas pedidas e não pelas
    // cortadas na última cotação: protege o tamanho da consulta. to vai até from + 120 meses.
    public const int MaxMonths = 120;

    // Os casos de uso recusam o período invertido antes de carregar o mercado, com o mesmo texto.
    public const string InvertedPeriodMessage = "A data inicial não pode ser depois da data final.";

    // RN-13, CDI: produto de 1 + CDI/100 de cada dia útil de [from, effectiveTo), só com cotação
    // publicada, nunca estimativa nem projeção. effectiveTo é o menor entre to e o dia útil seguinte
    // à última cotação (o fim é exclusivo), calculado antes de percorrer o intervalo: to além da
    // cobertura do calendário não é erro, porque o período termina na última cotação.
    public static IndexAccumulationResult Cdi(MarketData market, DateOnly from, DateOnly to)
    {
        ArgumentNullException.ThrowIfNull(market);
        EnsureOrdered(from, to);

        // Com o fim exclusivo, from == to é intervalo vazio mesmo num dia com cotação. A mensagem
        // própria evita dizer "não há cotação" para uma data que tem (risco 4 do QA da F12).
        if (from == to)
        {
            throw EmptyCdiPeriod(from, to);
        }

        var last = market.LastCdi ?? throw NoPublishedCdi(market.Calendar, from, to, hasAnyRate: false);

        var cutoff = market.Calendar.NextBusinessDay(last.Date);
        var effectiveTo = to < cutoff ? to : cutoff;

        // from a partir do fim efetivo não deixa dia útil no intervalo (e o calendário recusaria um
        // fim anterior ao início), então é período sem cotação como fim de semana.
        if (from < effectiveTo)
        {
            EnsureCdiSeriesStarted(market.Calendar, from);
        }

        var businessDays = from < effectiveTo
            ? market.Calendar.BusinessDaysBetween(from, effectiveTo)
            : Array.Empty<DateOnly>();

        if (businessDays.Count == 0)
        {
            throw NoPublishedCdi(market.Calendar, from, to, hasAnyRate: true);
        }

        var rates = new List<decimal>(businessDays.Count);
        foreach (var day in businessDays)
        {
            // Todo dia útil antes do fim efetivo é anterior ou igual à última cotação: sem valor, é lacuna.
            rates.Add(market.GetCdi(day)
                ?? throw new DomainException(
                    $"Não temos a cotação do CDI de {PtBrText.Date(day)}. Escolha outro período.",
                    $"Cotação de CDI ausente para {day:yyyy-MM-dd}."));
        }

        return new IndexAccumulationResult(ToPercentage(CdiFactor(rates, 100m)), effectiveTo);
    }

    // RN-13, IPCA: produto de 1 + IPCA/100 dos meses de competência do mês de from ao mês de to,
    // inclusive, sem pro rata e sem consultar o calendário. Todas as comparações são por mês. Com to
    // depois do último mês publicado, o período termina no último dia desse mês. O fator é
    // arredondado em 7 casas (D-10), a convenção que reproduz a Calculadora do Cidadão do Banco
    // Central; a regra foi inferida das saídas da calculadora, não de metodologia publicada.
    public static IndexAccumulationResult Ipca(MarketData market, DateOnly from, DateOnly to)
    {
        ArgumentNullException.ThrowIfNull(market);
        EnsureOrdered(from, to);

        var last = market.LastPublishedIpca ?? throw NoPublishedIpca(from, to, hasAnyRate: false);

        var fromMonth = FirstOfMonth(from);
        var toMonth = FirstOfMonth(to);

        if (fromMonth > last.Month)
        {
            throw NoPublishedIpca(from, to, hasAnyRate: true);
        }

        var effectiveMonth = toMonth < last.Month ? toMonth : last.Month;
        var effectiveTo = toMonth > last.Month ? last.Month.AddMonths(1).AddDays(-1) : to;

        try
        {
            var product = 1m;
            for (var month = fromMonth; month <= effectiveMonth; month = month.AddMonths(1))
            {
                var variation = market.GetIpca(month)
                    ?? throw MissingIpcaMonth(month);

                product *= 1 + variation / 100;
            }

            var factor = Math.Round(product, 7, MidpointRounding.AwayFromZero);

            return new IndexAccumulationResult(ToPercentage(factor), effectiveTo);
        }
        catch (OverflowException)
        {
            throw DecimalMath.Overflow();
        }
    }

    // Validações do período da RN-20, na ordem: datas invertidas, período vazio do CDI e limite.
    // O pré-fixado não tem série e o caso de uso o recusa antes; chegar aqui com ele é erro de uso.
    public static void EnsureMonthlyPeriod(IndexType indexType, DateOnly from, DateOnly to)
    {
        if (indexType is not (IndexType.Cdi or IndexType.Ipca))
        {
            throw new ArgumentOutOfRangeException(
                nameof(indexType), indexType, "Só CDI e IPCA têm variação mensal.");
        }

        EnsureOrdered(from, to);

        if (indexType == IndexType.Cdi && from == to)
        {
            throw EmptyCdiPeriod(from, to);
        }

        // from + 120 meses estoura DateOnly.MaxValue para from a partir de 9990-01; acima do corte
        // nenhum to válido passa do limite, então a guarda evita o ArgumentOutOfRangeException (500).
        if (from <= DateOnly.MaxValue.AddMonths(-MaxMonths))
        {
            var limit = from.AddMonths(MaxMonths);
            if (to > limit)
            {
                throw new DomainException(
                    $"O período pode ter no máximo {MaxMonths / 12} anos. Começando em {PtBrText.Date(from)}, "
                    + $"a data final vai até {PtBrText.Date(limit)}.",
                    $"O período não pode passar de {MaxMonths} meses: com início em {from:yyyy-MM-dd}, "
                    + $"a data final vai até {limit:yyyy-MM-dd}.",
                    [nameof(from), nameof(to)]);
            }
        }
    }

    // RN-20, CDI: a RN-13 aplicada ao pedaço de cada mês de [from, effectiveTo). O vazio é decidido
    // aqui, antes da RN-13, e a DomainException dela nunca é capturada para omitir mês: um mês sem
    // cotação antes da última é lacuna e recusa a resposta toda (D-3).
    public static IndexMonthlyVariation CdiMonthly(MarketData market, DateOnly from, DateOnly to)
    {
        ArgumentNullException.ThrowIfNull(market);
        EnsureMonthlyPeriod(IndexType.Cdi, from, to);

        // Sem cotação não há período coberto, e o calendário nem é consultado.
        if (market.LastCdi is not { } last)
        {
            return EmptyMonthly();
        }

        var cutoff = market.Calendar.NextBusinessDay(last.Date);
        var effectiveTo = to < cutoff ? to : cutoff;

        if (from >= effectiveTo)
        {
            return EmptyMonthly();
        }

        EnsureCdiSeriesStarted(market.Calendar, from);

        var months = new List<IndexMonthlyItem>();
        for (var month = FirstOfMonth(from); month < effectiveTo; month = month.AddMonths(1))
        {
            var nextMonth = month.AddMonths(1);
            var pieceFrom = from > month ? from : month;
            var pieceTo = effectiveTo < nextMonth ? effectiveTo : nextMonth;

            // Pedaço sem dia útil só existe nas pontas e não tem variação para mostrar (D-3).
            var pieceDays = market.Calendar.BusinessDaysBetween(pieceFrom, pieceTo).Count;
            if (pieceDays == 0)
            {
                continue;
            }

            var result = Cdi(market, pieceFrom, pieceTo);

            // D-4: parcial é a variação que não cobre o mês inteiro, medida pelos dias úteis.
            var isPartial = pieceDays < market.Calendar.BusinessDaysBetween(month, nextMonth).Count;

            months.Add(new IndexMonthlyItem(
                month, pieceFrom, result.EffectiveTo, result.AccumulatedPercentage, isPartial));
        }

        return months.Count == 0 ? EmptyMonthly() : new IndexMonthlyVariation(months, effectiveTo);
    }

    // RN-20, IPCA: a RN-13 aplicada a cada mês de competência de from até o menor entre o mês de to
    // e o último publicado. Sem pro rata, o item é o mês cheio e nunca é parcial (D-4).
    public static IndexMonthlyVariation IpcaMonthly(MarketData market, DateOnly from, DateOnly to)
    {
        ArgumentNullException.ThrowIfNull(market);
        EnsureMonthlyPeriod(IndexType.Ipca, from, to);

        if (market.LastPublishedIpca is not { } last || FirstOfMonth(from) > last.Month)
        {
            return EmptyMonthly();
        }

        var toMonth = FirstOfMonth(to);
        var lastMonth = toMonth < last.Month ? toMonth : last.Month;

        var months = new List<IndexMonthlyItem>();
        for (var month = FirstOfMonth(from); month <= lastMonth; month = month.AddMonths(1))
        {
            var lastDay = month.AddMonths(1).AddDays(-1);
            var itemFrom = from > month ? from : month;
            var itemTo = to < lastDay ? to : lastDay;

            var result = Ipca(market, itemFrom, itemTo);

            months.Add(new IndexMonthlyItem(
                month, itemFrom, result.EffectiveTo, result.AccumulatedPercentage, false));
        }

        var effectiveTo = toMonth > last.Month ? last.Month.AddMonths(1).AddDays(-1) : to;

        return new IndexMonthlyVariation(months, effectiveTo);
    }

    // RN-09, metodologia do caderno de fórmulas da B3: fator diário 1 + CDI/100 × percentual/100,
    // acumulado truncado em 16 casas a cada dia e fator final arredondado em 8 casas. As taxas vêm
    // em % ao dia (série 12 do SGS), na ordem dos dias úteis.
    public static decimal CdiFactor(IEnumerable<decimal> dailyRates, decimal percentOfCdi)
    {
        ArgumentNullException.ThrowIfNull(dailyRates);

        var accumulated = 1m;

        foreach (var rate in dailyRates)
        {
            try
            {
                var dailyFactor = 1 + rate / 100 * percentOfCdi / 100;
                accumulated = decimal.Truncate(accumulated * dailyFactor * CdiScale) / CdiScale;
            }
            catch (OverflowException)
            {
                throw DecimalMath.Overflow();
            }
        }

        return Math.Round(accumulated, 8, MidpointRounding.AwayFromZero);
    }

    // Seis casas explícitas, para o JSON sair 1.081673 e não 1.08167300.
    private static decimal ToPercentage(decimal factor)
    {
        return Math.Round((factor - 1) * 100, 6, MidpointRounding.AwayFromZero);
    }

    private static DateOnly FirstOfMonth(DateOnly date) => new(date.Year, date.Month, 1);

    private static void EnsureOrdered(DateOnly from, DateOnly to)
    {
        if (from > to)
        {
            throw new DomainException(InvertedPeriodMessage, fields: [nameof(from), nameof(to)]);
        }
    }

    private static IndexMonthlyVariation EmptyMonthly() => new([], null);

    private static DomainException EmptyCdiPeriod(DateOnly from, DateOnly to)
    {
        return new DomainException(
            "No CDI, a data final precisa ser depois da data inicial.",
            $"O período de {from:yyyy-MM-dd} a {to:yyyy-MM-dd} está vazio: no CDI a data final não "
            + "entra no acumulado, então to precisa ser posterior a from.",
            [nameof(from), nameof(to)]);
    }

    // O calendário recusaria a data: antes dele o motivo dito à pessoa é o início da série (D-5).
    private static void EnsureCdiSeriesStarted(BusinessDayCalendar calendar, DateOnly from)
    {
        if (from < calendar.CoverageStart)
        {
            throw CdiBeforeSeries(calendar, calendar.OutsideCoverageDetail(from));
        }
    }

    private static DomainException CdiBeforeSeries(BusinessDayCalendar calendar, string detail) =>
        new($"Só temos o CDI a partir de {PtBrText.Month(calendar.CoverageStart)}.",
            detail, ["from"]);

    private static DomainException IpcaBeforeSeries(string detail) =>
        new($"Só temos a inflação (IPCA) a partir de {PtBrText.Month(IndexRate.SeriesStart)}.",
            detail, ["from"]);

    private static DomainException MissingIpcaMonth(DateOnly month)
    {
        var detail = $"Cotação de IPCA ausente para {month:yyyy-MM}.";

        return month < IndexRate.SeriesStart
            ? IpcaBeforeSeries(detail)
            : new DomainException(
                $"Não temos a inflação (IPCA) de {PtBrText.Month(month)}. Escolha outro período.", detail);
    }

    // Sem nenhuma cotação do indexador no banco, o dado que falta não é causado pelo período (D-7),
    // salvo quando o período começa antes da série.
    private static DomainException NoPublishedCdi(
        BusinessDayCalendar calendar, DateOnly from, DateOnly to, bool hasAnyRate)
    {
        var detail = NoPublishedRateDetail("CDI", from, to);

        if (from < calendar.CoverageStart)
        {
            return CdiBeforeSeries(calendar, detail);
        }

        if (!hasAnyRate)
        {
            return new DomainException("Ainda não temos cotações do CDI. Tente de novo mais tarde.", detail);
        }

        // No CDI a data final não entra, então o período é citado até o último dia incluído.
        var lastDay = to.AddDays(-1);
        var period = lastDay == from
            ? $"em {PtBrText.Date(from)}"
            : $"entre {PtBrText.Date(from)} e {PtBrText.Date(lastDay)}";

        return new DomainException(
            $"Não há cotação do CDI {period}. Escolha outro período.", detail, ["from", "to"]);
    }

    private static DomainException NoPublishedIpca(DateOnly from, DateOnly to, bool hasAnyRate)
    {
        var detail = NoPublishedRateDetail("IPCA", from, to);

        if (from < IndexRate.SeriesStart)
        {
            return IpcaBeforeSeries(detail);
        }

        if (!hasAnyRate)
        {
            return new DomainException("Ainda não temos a inflação (IPCA). Tente de novo mais tarde.", detail);
        }

        var period = FirstOfMonth(from) == FirstOfMonth(to)
            ? $"de {PtBrText.Month(from)}"
            : $"entre {PtBrText.Date(from)} e {PtBrText.Date(to)}";

        return new DomainException(
            $"Ainda não temos a inflação (IPCA) {period}. Escolha outro período.", detail, ["from", "to"]);
    }

    private static string NoPublishedRateDetail(string index, DateOnly from, DateOnly to) =>
        $"Não há cotação de {index} publicada no período de {from:yyyy-MM-dd} a {to:yyyy-MM-dd}.";
}
