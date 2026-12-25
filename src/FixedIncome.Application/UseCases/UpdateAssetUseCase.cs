using FixedIncome.Application.Common;
using FixedIncome.Application.DTOs;
using FixedIncome.Application.Repositories;
using FixedIncome.Domain.Common;

namespace FixedIncome.Application.UseCases;

public interface IUpdateAssetUseCase
{
    Task<ApiResponse<AssetResponse>> ExecuteAsync(Guid ownerId, Guid id, UpdateAssetRequest request);
}

public class UpdateAssetUseCase : IUpdateAssetUseCase
{
    private readonly IFixedIncomeAssetRepository _assetRepository;
    private readonly IPositionRepository _positionRepository;

    public UpdateAssetUseCase(IFixedIncomeAssetRepository assetRepository, IPositionRepository positionRepository)
    {
        _assetRepository = assetRepository;
        _positionRepository = positionRepository;
    }

    public async Task<ApiResponse<AssetResponse>> ExecuteAsync(Guid ownerId, Guid id, UpdateAssetRequest request)
    {
        var asset = await _assetRepository.GetByIdAsync(ownerId, id);

        if (asset is null)
        {
            return AssetNotFound.Response<AssetResponse>(id);
        }

        try
        {
            var positions = await _positionRepository.GetByAssetIdAsync(ownerId, id);
            var hasPositions = positions.Any();

            asset.Update(
                request.Name,
                request.Issuer,
                request.Rate!.Value,
                request.IssueDate!.Value,
                request.MaturityDate!.Value,
                hasPositions);

            await _assetRepository.UpdateAsync(asset);

            return ApiResponse<AssetResponse>.Ok(AssetResponse.FromEntity(asset));
        }
        catch (DomainException ex)
        {
            return ApiResponse<AssetResponse>.BadRequest(ex);
        }
        catch (ConcurrencyConflictException ex)
        {
            return ApiResponse<AssetResponse>.Conflict(ex.Message);
        }
    }
}
