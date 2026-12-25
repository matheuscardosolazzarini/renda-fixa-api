using FixedIncome.Domain.Entities;

namespace FixedIncome.Application.Repositories;

public interface IFixedIncomeAssetRepository
{
    // RN-26: toda leitura exige a conta dona, e o filtro vai na consulta.
    Task<IEnumerable<FixedIncomeAsset>> GetAllAsync(Guid ownerId, CancellationToken cancellationToken = default);

    // A leitura por id é rastreada para preservar o xmin até UpdateAsync/DeleteAsync.
    Task<FixedIncomeAsset?> GetByIdAsync(Guid ownerId, Guid id, CancellationToken cancellationToken = default);

    Task AddAsync(FixedIncomeAsset asset);

    Task UpdateAsync(FixedIncomeAsset asset);

    Task DeleteAsync(FixedIncomeAsset asset);
}
