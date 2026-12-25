using FixedIncome.Application.Common;
using FixedIncome.Application.Repositories;
using FixedIncome.Domain.Entities;
using FixedIncome.Infrastructure.Context;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace FixedIncome.Infrastructure.Repositories;

public class PositionRepository : IPositionRepository
{
    private readonly FixedIncomeDbContext _context;

    public PositionRepository(FixedIncomeDbContext context)
    {
        _context = context;
    }

    public async Task<IEnumerable<Position>> GetAllAsync(Guid ownerId, CancellationToken cancellationToken = default)
    {
        return await OwnedBy(ownerId)
            .OrderByDescending(p => p.ApplicationDate)
            .ToListAsync(cancellationToken);
    }

    public async Task<Position?> GetByIdAsync(Guid ownerId, Guid id, CancellationToken cancellationToken = default)
    {
        return await OwnedBy(ownerId)
            .FirstOrDefaultAsync(p => p.Id == id, cancellationToken);
    }

    public async Task<IEnumerable<Position>> GetByAssetIdAsync(Guid ownerId, Guid assetId, CancellationToken cancellationToken = default)
    {
        return await OwnedBy(ownerId)
            .Where(p => p.AssetId == assetId)
            .OrderByDescending(p => p.ApplicationDate)
            .ToListAsync(cancellationToken);
    }

    public Task<int> CountAsync(Guid ownerId, CancellationToken cancellationToken = default) =>
        OwnedBy(ownerId).CountAsync(cancellationToken);

    public async Task AddAsync(Position position, FixedIncomeAsset asset)
    {
        if (_context.Entry(asset).State == EntityState.Detached)
        {
            throw new InvalidOperationException("O título precisa ter sido lido pelo mesmo contexto antes de gravar o aporte.");
        }

        // RN-06 sob concorrência: o aporte regrava o título conferindo o xmin lido, na mesma transação.
        // A FK só trava a linha do título em FOR KEY SHARE, que não conflita com o UPDATE de datas; sem
        // este toque, uma alteração de datas simultânea e o aporte gravariam os dois.
        await _context.Positions.AddAsync(position);
        _context.Entry(asset).State = EntityState.Modified;
        try
        {
            await _context.SaveChangesAsync();
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new ConcurrencyConflictException();
        }
        catch (DbUpdateException exception) when (
            exception.InnerException is PostgresException postgresException
            && postgresException.SqlState == PostgresErrorCodes.ForeignKeyViolation
            && postgresException.ConstraintName == "FK_position_fixed_income_asset_asset_id")
        {
            // O título foi removido entre a leitura e a gravação do aporte: é a mesma disputa protegida pela RN-06.
            throw new ConcurrencyConflictException();
        }
    }

    // RN-26: o aporte não guarda o dono, ele é o do título. O filtro fica na consulta, nunca depois dela.
    private IQueryable<Position> OwnedBy(Guid ownerId) =>
        _context.Positions
            .AsNoTracking()
            .Where(p => _context.FixedIncomeAssets.Any(a => a.Id == p.AssetId && a.OwnerId == ownerId));
}
