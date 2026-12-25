using FixedIncome.Application.Common;
using FixedIncome.Application.Repositories;
using FixedIncome.Domain.Entities;
using FixedIncome.Infrastructure.Context;
using Microsoft.EntityFrameworkCore;

namespace FixedIncome.Infrastructure.Repositories;

public class FixedIncomeAssetRepository : IFixedIncomeAssetRepository
{
    private readonly FixedIncomeDbContext _context;

    public FixedIncomeAssetRepository(FixedIncomeDbContext context)
    {
        _context = context;
    }

    public async Task<IEnumerable<FixedIncomeAsset>> GetAllAsync(Guid ownerId, CancellationToken cancellationToken = default)
    {
        return await _context.FixedIncomeAssets
            .AsNoTracking()
            .Where(a => a.OwnerId == ownerId)
            .OrderBy(a => a.Name)
            .ToListAsync(cancellationToken);
    }

    public async Task<FixedIncomeAsset?> GetByIdAsync(Guid ownerId, Guid id, CancellationToken cancellationToken = default)
    {
        return await _context.FixedIncomeAssets
            .FirstOrDefaultAsync(a => a.Id == id && a.OwnerId == ownerId, cancellationToken);
    }

    public async Task AddAsync(FixedIncomeAsset asset)
    {
        await _context.FixedIncomeAssets.AddAsync(asset);
        await _context.SaveChangesAsync();
    }

    public async Task UpdateAsync(FixedIncomeAsset asset)
    {
        try
        {
            _context.FixedIncomeAssets.Update(asset);
            await _context.SaveChangesAsync();
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new ConcurrencyConflictException();
        }
    }

    public async Task DeleteAsync(FixedIncomeAsset asset)
    {
        try
        {
            _context.FixedIncomeAssets.Remove(asset);
            await _context.SaveChangesAsync();
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new ConcurrencyConflictException();
        }
    }
}
