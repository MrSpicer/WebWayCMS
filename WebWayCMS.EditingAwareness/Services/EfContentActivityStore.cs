using Microsoft.EntityFrameworkCore;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;

namespace WebWayCMS.Data.Services.Editing;

/// <summary>
/// Keeps the editors' change feed in the CMS database's <c>ContentActivity</c> table. Portable LINQ only; the
/// change tracker is cleared after every write.
/// </summary>
public sealed class EfContentActivityStore : IContentActivityStore
{
    internal const int PruneBatchSize = 1000;

    private readonly CmsDbContext _context;

    public EfContentActivityStore(CmsDbContext context)
    {
        _context = context ?? throw new ArgumentNullException(nameof(context));
    }

    public async Task AppendAsync(IReadOnlyCollection<ContentActivityDTO> rows, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(rows);
        if (rows.Count == 0)
            return;

        _context.Set<ContentActivityDTO>().AddRange(rows);
        try
        {
            await _context.SaveChangesAsync(ct);
        }
        finally
        {
            _context.ChangeTracker.Clear();
        }
    }

    public async Task<long> GetCursorAsync(CancellationToken ct = default)
        => await _context.Set<ContentActivityDTO>().AsNoTracking().MaxAsync(a => (long?)a.Id, ct) ?? 0;

    public async Task<IReadOnlyList<ContentActivityDTO>> ListSinceAsync(
        Guid nodeId, Guid? rootNodeId, long afterId, int take, CancellationToken ct = default)
    {
        if (take <= 0)
            return [];

        var rows = _context.Set<ContentActivityDTO>().AsNoTracking().Where(a => a.Id > afterId);
        rows = rootNodeId is { } root
            ? rows.Where(a => a.NodeId == nodeId || a.NodeId == root || a.RootNodeId == root)
            : rows.Where(a => a.NodeId == nodeId);

        return await rows.OrderBy(a => a.Id).Take(take).ToListAsync(ct);
    }

    public async Task<int> PruneAsync(DateTime beforeUtc, CancellationToken ct = default)
    {
        var removed = 0;
        while (true)
        {
            var batch = await _context.Set<ContentActivityDTO>()
                .Where(a => a.OccurredUtc < beforeUtc)
                .OrderBy(a => a.Id)
                .Take(PruneBatchSize)
                .ToListAsync(ct);
            if (batch.Count == 0)
                return removed;

            _context.RemoveRange(batch);
            await _context.SaveChangesAsync(ct);
            _context.ChangeTracker.Clear();
            removed += batch.Count;
        }
    }

    public async Task<IReadOnlyList<ContentActivityDTO>> ListForUserAsync(string userId, CancellationToken ct = default)
        => await _context.Set<ContentActivityDTO>().AsNoTracking()
            .Where(a => a.UserId == userId)
            .OrderByDescending(a => a.Id)
            .ToListAsync(ct);

    public async Task<int> DeleteForUserAsync(string userId, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(userId);
        var removed = 0;
        while (true)
        {
            var batch = await _context.Set<ContentActivityDTO>()
                .Where(a => a.UserId == userId)
                .OrderBy(a => a.Id)
                .Take(PruneBatchSize)
                .ToListAsync(ct);
            if (batch.Count == 0)
                return removed;

            _context.RemoveRange(batch);
            await _context.SaveChangesAsync(ct);
            _context.ChangeTracker.Clear();
            removed += batch.Count;
        }
    }
}
