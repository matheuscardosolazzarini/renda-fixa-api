using FixedIncome.Application.Common;
using FixedIncome.Application.DTOs;
using FixedIncome.Application.Providers;
using FixedIncome.Application.Repositories;
using FixedIncome.Domain.Entities;
using FixedIncome.Domain.Enums;
using FixedIncome.Domain.ValueObjects;
using Microsoft.Extensions.Logging;

namespace FixedIncome.Application.UseCases;

public interface IImportIndexRatesUseCase
{
    Task<ApiResponse<ImportIndexRatesResponse>> ExecuteAsync(CancellationToken cancellationToken = default);
}

public class ImportIndexRatesUseCase : IImportIndexRatesUseCase
{
    // Acima disso, um pedido só, do primeiro ao último dia que falta: é o único caso em que cotação já gravada é
    // pedida de novo, e evita centenas de pedidos ao SGS numa série muito furada.
    private const int MaxGapRequests = 5;

    private readonly IIndexRateProvider _provider;
    private readonly IIndexRateRepository _indexRateRepository;
    private readonly IHolidayRepository _holidayRepository;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<ImportIndexRatesUseCase> _logger;

    public ImportIndexRatesUseCase(
        IIndexRateProvider provider,
        IIndexRateRepository indexRateRepository,
        IHolidayRepository holidayRepository,
        TimeProvider timeProvider,
        ILogger<ImportIndexRatesUseCase> logger)
    {
        _provider = provider;
        _indexRateRepository = indexRateRepository;
        _holidayRepository = holidayRepository;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    public async Task<ApiResponse<ImportIndexRatesResponse>> ExecuteAsync(CancellationToken cancellationToken = default)
    {
        // R-01: "até hoje" é a data de Brasília; a UTC entre 21h e 24h já é a do dia seguinte.
        var today = DateOnly.FromDateTime(_timeProvider.GetLocalNow().DateTime);

        var failedTypes = new List<IndexType>();
        var cdiImported = 0;
        var cdiDiscarded = 0;
        var ipcaImported = 0;

        // Um tipo que falha não impede o outro: cada um é importado e registrado à parte.
        try
        {
            (cdiImported, cdiDiscarded) = await ImportCdiAsync(today, cancellationToken);
        }
        catch (Exception ex) when (!IsRequestedCancellation(ex, cancellationToken))
        {
            // Falha do provedor, dado inválido (DomainException, FormatException, JsonException) ou
            // do banco: a importação roda em segundo plano e não pode derrubar o processo.
            _logger.LogError(ex, "Falha ao importar as cotações de {IndexType}.", IndexType.Cdi);
            failedTypes.Add(IndexType.Cdi);
        }

        try
        {
            ipcaImported = await ImportIpcaAsync(today, cancellationToken);
        }
        catch (Exception ex) when (!IsRequestedCancellation(ex, cancellationToken))
        {
            _logger.LogError(ex, "Falha ao importar as cotações de {IndexType}.", IndexType.Ipca);
            failedTypes.Add(IndexType.Ipca);
        }

        if (failedTypes.Count > 0)
        {
            return ApiResponse<ImportIndexRatesResponse>.InternalError(
                $"Falha ao importar as cotações de {string.Join(" e ", failedTypes)}.");
        }

        return ApiResponse<ImportIndexRatesResponse>.Ok(
            new ImportIndexRatesResponse(cdiImported, cdiDiscarded, ipcaImported));
    }

    // Desligamento pedido por quem chamou não é falha de importação. Um cancelamento que o token não pediu,
    // como o estouro do limite de tempo do SGS, continua registrado.
    private static bool IsRequestedCancellation(Exception exception, CancellationToken cancellationToken) =>
        exception is OperationCanceledException && cancellationToken.IsCancellationRequested;

    // A busca incremental parte do próximo dia útil após a última data importada, e não do dia seguinte: cotação
    // de CDI em dia não útil é descartada e não avança a última data, então partir de "last + 1"
    // pediria a mesma data (e repetiria o mesmo aviso) a cada execução.
    private async Task<(int Imported, int Discarded)> ImportCdiAsync(DateOnly today, CancellationToken cancellationToken)
    {
        var last = await _indexRateRepository.GetLastReferenceDateAsync(IndexType.Cdi);
        var calendar = new BusinessDayCalendar(await _holidayRepository.GetAllAsync());
        var from = last is null ? IndexRate.SeriesStart : calendar.NextBusinessDay(last.Value);

        var (imported, discarded) = await ImportNewCdiAsync(from, today, calendar, cancellationToken);

        if (last is null)
        {
            return (imported, discarded);
        }

        // Só vale porque a série começa em 2020: antes disso há dias úteis sem cotação publicada.
        var start = calendar.CoverageStart > IndexRate.SeriesStart ? calendar.CoverageStart : IndexRate.SeriesStart;
        IReadOnlyList<DateOnly> expected = start < last ? calendar.BusinessDaysBetween(start, last.Value) : [];

        return (imported + await FillGapsAsync(IndexType.Cdi, expected, cancellationToken), discarded);
    }

    private async Task<(int Imported, int Discarded)> ImportNewCdiAsync(
        DateOnly from, DateOnly today, BusinessDayCalendar calendar, CancellationToken cancellationToken)
    {
        if (from > today)
        {
            return (0, 0);
        }

        var fetched = (await _provider.FetchAsync(IndexType.Cdi, from, today, cancellationToken)).ToList();
        if (fetched.Count == 0)
        {
            return (0, 0);
        }

        var accepted = new List<IndexRate>();

        foreach (var rate in fetched)
        {
            // A entidade não conhece o calendário, então a checagem de dia útil fica aqui: cotação
            // de CDI em dia não útil é dado suspeito e entraria no produtório se fosse gravada.
            if (!calendar.IsBusinessDay(rate.ReferenceDate))
            {
                _logger.LogWarning(
                    "Cotação de CDI de {ReferenceDate} descartada: a data não é dia útil.", rate.ReferenceDate);
                continue;
            }

            accepted.Add(rate);
        }

        await _indexRateRepository.UpsertAsync(accepted);

        return (accepted.Count, fetched.Count - accepted.Count);
    }

    private async Task<int> ImportIpcaAsync(DateOnly today, CancellationToken cancellationToken)
    {
        var last = await _indexRateRepository.GetLastReferenceDateAsync(IndexType.Ipca);

        // O IPCA mensal é datado no dia 1 do mês de referência. A busca incremental parte do dia 1 do
        // mês seguinte ao último publicado; "o dia seguinte" cairia no dia 2 e perderia o mês.
        var from = last?.AddMonths(1) ?? IndexRate.SeriesStart;

        var imported = await ImportNewIpcaAsync(from, today, cancellationToken);

        // Sem o calendário: o IPCA é importado mesmo sem nenhum feriado cadastrado. Sem cotação gravada, last é
        // nulo e não há mês esperado.
        var expected = new List<DateOnly>();
        for (var month = IndexRate.SeriesStart; month < last; month = month.AddMonths(1))
        {
            expected.Add(month);
        }

        return imported + await FillGapsAsync(IndexType.Ipca, expected, cancellationToken);
    }

    private async Task<int> ImportNewIpcaAsync(DateOnly from, DateOnly today, CancellationToken cancellationToken)
    {
        if (from > today)
        {
            return 0;
        }

        var fetched = (await _provider.FetchAsync(IndexType.Ipca, from, today, cancellationToken)).ToList();

        await _indexRateRepository.UpsertAsync(fetched);

        return fetched.Count;
    }

    // Roda depois da busca incremental: se ela falha, o preenchimento nem é tentado, porque a fonte é a mesma.
    // expected são as datas que a série deveria ter, em ordem, até antes da última já gravada. Só as que faltam são
    // gravadas, período a período, para que uma falha no meio não perca o que já chegou. Devolve quantas foram
    // recuperadas.
    private async Task<int> FillGapsAsync(
        IndexType type, IReadOnlyList<DateOnly> expected, CancellationToken cancellationToken)
    {
        if (expected.Count == 0)
        {
            return 0;
        }

        var stored = (await _indexRateRepository.GetByIndexTypeAndPeriodAsync(
                type, expected[0], expected[^1], cancellationToken))
            .Select(rate => rate.ReferenceDate)
            .ToHashSet();
        var periods = MissingPeriods(expected, stored);

        if (periods.Count == 0)
        {
            return 0;
        }

        var missing = expected.Where(date => !stored.Contains(date)).ToHashSet();
        var total = missing.Count;
        _logger.LogInformation(
            "Lacuna na série {IndexType}: {Count} cotação(ões) faltando entre {From:yyyy-MM-dd} e {To:yyyy-MM-dd}.",
            type, total, periods[0].From, periods[^1].To);

        if (periods.Count > MaxGapRequests)
        {
            periods = [(periods[0].From, periods[^1].To)];
        }

        foreach (var (from, to) in periods)
        {
            var fetched = await _provider.FetchAsync(type, from, to, cancellationToken);
            // Remove devolve falso para o que não faltava: cotação já gravada nunca é alterada.
            var recovered = fetched.Where(rate => missing.Remove(rate.ReferenceDate)).ToList();

            await _indexRateRepository.UpsertAsync(recovered);
        }

        if (missing.Count > 0)
        {
            _logger.LogWarning(
                "Lacuna na série {IndexType} continua: a fonte não trouxe {Count} cotação(ões), "
                + "que serão pedidas de novo na próxima importação.",
                type, missing.Count);
        }

        return total - missing.Count;
    }

    // Períodos contínuos na sequência esperada, e não no calendário civil: no CDI, sexta e segunda são vizinhas.
    private static List<(DateOnly From, DateOnly To)> MissingPeriods(
        IReadOnlyList<DateOnly> expected, IReadOnlySet<DateOnly> stored)
    {
        var periods = new List<(DateOnly From, DateOnly To)>();
        var isOpen = false;

        foreach (var date in expected)
        {
            if (stored.Contains(date))
            {
                isOpen = false;
                continue;
            }

            if (isOpen)
            {
                periods[^1] = (periods[^1].From, date);
            }
            else
            {
                periods.Add((date, date));
                isOpen = true;
            }
        }

        return periods;
    }
}
