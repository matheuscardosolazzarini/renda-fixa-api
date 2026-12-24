using FixedIncome.Domain.Entities;

namespace FixedIncome.Application.Repositories;

public interface IPositionRepository
{
    Task<IEnumerable<Position>> GetAllAsync(CancellationToken cancellationToken = default);

    Task<Position?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);

    // Usado para impedir a remoção de um título com aportes e para a consolidação da carteira na F5.
    Task<IEnumerable<Position>> GetByAssetIdAsync(Guid assetId, CancellationToken cancellationToken = default);

    Task<int> CountAsync(CancellationToken cancellationToken = default);

    Task AddAsync(Position position, FixedIncomeAsset asset);
}
