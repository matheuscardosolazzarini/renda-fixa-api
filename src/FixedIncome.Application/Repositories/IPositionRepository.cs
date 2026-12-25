using FixedIncome.Domain.Entities;

namespace FixedIncome.Application.Repositories;

public interface IPositionRepository
{
    // RN-26: o aporte é da conta dona do título; toda leitura e a contagem exigem essa conta.
    Task<IEnumerable<Position>> GetAllAsync(Guid ownerId, CancellationToken cancellationToken = default);

    Task<Position?> GetByIdAsync(Guid ownerId, Guid id, CancellationToken cancellationToken = default);

    // Usado para impedir a remoção de um título com aportes e para a consolidação da carteira na F5.
    Task<IEnumerable<Position>> GetByAssetIdAsync(Guid ownerId, Guid assetId, CancellationToken cancellationToken = default);

    Task<int> CountAsync(Guid ownerId, CancellationToken cancellationToken = default);

    Task AddAsync(Position position, FixedIncomeAsset asset);
}
