using FixedIncome.Application.Common;
using FixedIncome.Application.DTOs;
using FixedIncome.Application.Repositories;
using FixedIncome.Domain.Common;
using FixedIncome.Domain.Entities;
using FixedIncome.Domain.ValueObjects;

namespace FixedIncome.Application.UseCases;

public interface ICreatePositionUseCase
{
    Task<ApiResponse<PositionResponse>> ExecuteAsync(Guid ownerId, CreatePositionRequest request);
}

public class CreatePositionUseCase : ICreatePositionUseCase
{
    private readonly IPositionRepository _positionRepository;
    private readonly IFixedIncomeAssetRepository _assetRepository;
    private readonly IHolidayRepository _holidayRepository;
    private readonly PortfolioLimits _limits;

    public CreatePositionUseCase(
        IPositionRepository positionRepository,
        IFixedIncomeAssetRepository assetRepository,
        IHolidayRepository holidayRepository,
        PortfolioLimits limits)
    {
        _positionRepository = positionRepository;
        _assetRepository = assetRepository;
        _holidayRepository = holidayRepository;
        _limits = limits;
    }

    public async Task<ApiResponse<PositionResponse>> ExecuteAsync(Guid ownerId, CreatePositionRequest request)
    {
        var asset = await _assetRepository.GetByIdAsync(ownerId, request.AssetId!.Value);

        if (asset is null)
        {
            return AssetNotFound.Response<PositionResponse>(request.AssetId!.Value, "assetId");
        }

        try
        {
            var position = new Position(asset, request.InvestedAmount!.Value, request.ApplicationDate!.Value);

            // B-02 (RN-08): aporte que o calendário não cobre nunca poderia ser projetado e
            // derrubaria o consolidado depois; é rejeitado já no registro.
            var calendar = new BusinessDayCalendar(await _holidayRepository.GetAllAsync());
            calendar.EnsureCovers(request.ApplicationDate!.Value, "applicationDate");

            // RN-22: sem trava, depósitos simultâneos podem passar do teto em poucas unidades.
            var count = await _positionRepository.CountAsync(ownerId);
            if (count >= _limits.MaxPositions)
            {
                return ApiResponse<PositionResponse>.BadRequest(
                    $"Sua carteira chegou ao limite de {PtBrText.Number(_limits.MaxPositions)} depósitos e não aceita novos.",
                    $"A carteira tem {count} depósitos e o teto em Portfolio:MaxPositions é {_limits.MaxPositions}.");
            }

            await _positionRepository.AddAsync(position, asset);

            return ApiResponse<PositionResponse>.Created(PositionResponse.FromEntity(position));
        }
        catch (ConcurrencyConflictException ex)
        {
            return ApiResponse<PositionResponse>.Conflict(ex.Message);
        }
        catch (DomainException ex)
        {
            return ApiResponse<PositionResponse>.BadRequest(ex);
        }
    }
}
