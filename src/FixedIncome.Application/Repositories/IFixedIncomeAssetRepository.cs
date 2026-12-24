using FixedIncome.Domain.Entities;

namespace FixedIncome.Application.Repositories;

public interface IFixedIncomeAssetRepository
{
    Task<IEnumerable<FixedIncomeAsset>> GetAllAsync(CancellationToken cancellationToken = default);

    // A leitura por id é rastreada para preservar o xmin até UpdateAsync/DeleteAsync.
    Task<FixedIncomeAsset?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);

    Task AddAsync(FixedIncomeAsset asset);

    Task UpdateAsync(FixedIncomeAsset asset);

    Task DeleteAsync(FixedIncomeAsset asset);
}
