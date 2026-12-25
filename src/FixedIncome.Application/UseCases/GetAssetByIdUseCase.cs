using FixedIncome.Application.Common;
using FixedIncome.Application.DTOs;
using FixedIncome.Application.Repositories;

namespace FixedIncome.Application.UseCases;

public interface IGetAssetByIdUseCase
{
    Task<ApiResponse<AssetResponse>> ExecuteAsync(Guid ownerId, Guid id);
}

public class GetAssetByIdUseCase : IGetAssetByIdUseCase
{
    private readonly IFixedIncomeAssetRepository _repository;

    public GetAssetByIdUseCase(IFixedIncomeAssetRepository repository)
    {
        _repository = repository;
    }

    public async Task<ApiResponse<AssetResponse>> ExecuteAsync(Guid ownerId, Guid id)
    {
        var asset = await _repository.GetByIdAsync(ownerId, id);

        if (asset is null)
        {
            return AssetNotFound.Response<AssetResponse>(id);
        }

        return ApiResponse<AssetResponse>.Ok(AssetResponse.FromEntity(asset));
    }
}
