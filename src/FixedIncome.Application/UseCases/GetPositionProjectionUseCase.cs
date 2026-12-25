using FixedIncome.Application.Common;
using FixedIncome.Application.DTOs;
using FixedIncome.Application.Repositories;
using FixedIncome.Application.Services;
using FixedIncome.Domain.Common;

namespace FixedIncome.Application.UseCases;

public interface IGetPositionProjectionUseCase
{
    Task<ApiResponse<PositionProjectionResponse>> ExecuteAsync(Guid ownerId, Guid positionId, DateOnly? referenceDate, CancellationToken cancellationToken = default);
}

public class GetPositionProjectionUseCase : IGetPositionProjectionUseCase
{
    private readonly IPositionRepository _positionRepository;
    private readonly IFixedIncomeAssetRepository _assetRepository;
    private readonly MarketDataLoader _marketDataLoader;
    private readonly TimeProvider _timeProvider;

    public GetPositionProjectionUseCase(
        IPositionRepository positionRepository,
        IFixedIncomeAssetRepository assetRepository,
        MarketDataLoader marketDataLoader,
        TimeProvider timeProvider)
    {
        _positionRepository = positionRepository;
        _assetRepository = assetRepository;
        _marketDataLoader = marketDataLoader;
        _timeProvider = timeProvider;
    }

    public async Task<ApiResponse<PositionProjectionResponse>> ExecuteAsync(Guid ownerId, Guid positionId, DateOnly? referenceDate, CancellationToken cancellationToken = default)
    {
        var position = await _positionRepository.GetByIdAsync(ownerId, positionId, cancellationToken);

        if (position is null)
        {
            return ApiResponse<PositionProjectionResponse>.NotFound(
                "Não encontramos este depósito.", $"Posição com id {positionId} não encontrada.");
        }

        var asset = await _assetRepository.GetByIdAsync(ownerId, position.AssetId, cancellationToken);

        if (asset is null)
        {
            return ApiResponse<PositionProjectionResponse>.NotFound(
                "Não encontramos o investimento deste depósito.",
                $"Título vinculado à posição {positionId} não encontrado.");
        }

        try
        {
            // DomainException do calendário (data fora da cobertura) e da cotação ausente (RN-09)
            // viram 400, como as demais violações de regra.
            DateOnly date;

            if (referenceDate is not null)
            {
                date = referenceDate.Value;
            }
            else
            {
                var (defaultDate, fromCdi) = await ResolveDefaultReferenceDateAsync(cancellationToken);
                date = defaultDate;

                // B-03: a data padrão não foi escolhida pelo usuário, então o erro precisa dizer
                // qual foi e como ela saiu, para ele saber que pode informar referenceDate.
                if (date < position.ApplicationDate)
                {
                    var origin = fromCdi
                        ? "o dia útil seguinte à última cotação de CDI"
                        : "a data de hoje em Brasília, pois não há cotação de CDI importada";

                    return ApiResponse<PositionProjectionResponse>.BadRequest(
                        $"Este depósito começa em {PtBrText.Date(position.ApplicationDate)}. "
                        + "Escolha uma data a partir desse dia.",
                        $"A data de referência padrão ({date:yyyy-MM-dd}, {origin}) "
                        + $"é anterior à data de aporte ({position.ApplicationDate:yyyy-MM-dd}). "
                        + "Informe referenceDate.",
                        ["referenceDate"]);
                }
            }

            var market = await _marketDataLoader.LoadAsync(position.ApplicationDate, date, cancellationToken);
            var projection = position.Project(asset, date, market);

            var response = PositionProjectionResponse.FromProjection(
                position.Id, asset.Id, projection, date, position.ApplicationDate);

            return ApiResponse<PositionProjectionResponse>.Ok(response);
        }
        // R-10: a causa mais comum de CDI ausente é a importação desligada ou ainda não executada.
        catch (DomainException ex) when (ex.IsMissingRate)
        {
            return ApiResponse<PositionProjectionResponse>.BadRequest(
                ex.Message, ImportHint.AppendTo(ex.Detail), ex.Fields);
        }
        catch (DomainException ex)
        {
            return ApiResponse<PositionProjectionResponse>.BadRequest(ex);
        }
    }

    // Mesma regra do resumo da carteira (achado I2): sem data, vale o dia útil seguinte à última
    // cotação de CDI importada; sem nenhuma cotação, a data de hoje em Brasília (R-01), nunca a
    // data UTC, que entre 21h e 24h já é a do dia seguinte.
    private async Task<(DateOnly Date, bool FromCdi)> ResolveDefaultReferenceDateAsync(CancellationToken cancellationToken)
    {
        var fromCdi = await _marketDataLoader.GetDefaultReferenceDateAsync(cancellationToken);

        return fromCdi is not null
            ? (fromCdi.Value, true)
            : (DateOnly.FromDateTime(_timeProvider.GetLocalNow().DateTime), false);
    }
}
