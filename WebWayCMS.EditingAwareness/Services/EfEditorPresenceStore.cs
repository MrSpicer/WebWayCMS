using Microsoft.EntityFrameworkCore;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;

namespace WebWayCMS.Data.Services.Editing;

/// <summary>
/// Keeps editor presence in the CMS database's <c>EditorPresence</c> table. Portable LINQ only: the upsert is a
/// find-then-update-or-add, and an insert that loses a race with the same session's other request is retried as an
/// update. The change tracker is cleared after every write, so a long-lived context never accumulates rows.
/// </summary>
public sealed class EfEditorPresenceStore : IEditorPresenceStore
{
    internal const int PruneBatchSize = 500;

    private readonly CmsDbContext _context;

    public EfEditorPresenceStore(CmsDbContext context)
    {
        _context = context ?? throw new ArgumentNullException(nameof(context));
    }

    public async Task<bool> BeatAsync(EditorPresenceBeat beat, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(beat);
        try
        {
            return await TryBeatAsync(beat, ct);
        }
        catch (DbUpdateException)
        {
            // Another request of the same session inserted the row first: it exists now, so update it.
            _context.ChangeTracker.Clear();
            return await TryBeatAsync(beat, ct);
        }
        finally
        {
            _context.ChangeTracker.Clear();
        }
    }

    private async Task<bool> TryBeatAsync(EditorPresenceBeat beat, CancellationToken ct)
    {
        var set = _context.Set<EditorPresenceDTO>();
        var row = await set.FirstOrDefaultAsync(p => p.SessionId == beat.SessionId, ct);
        if (row is null)
        {
            set.Add(new EditorPresenceDTO
            {
                SessionId = beat.SessionId,
                UserId = beat.UserId,
                StartedUtc = beat.AtUtc
            }.With(beat));
        }
        else
        {
            if (!string.Equals(row.UserId, beat.UserId, StringComparison.Ordinal))
                return false;
            // A page that moved to another item starts a new presence there.
            if (row.NodeId != beat.NodeId || row.Screen != beat.Screen)
                row.StartedUtc = beat.AtUtc;
            row.With(beat);
        }

        await _context.SaveChangesAsync(ct);
        return true;
    }

    public async Task LeaveAsync(Guid sessionId, string userId, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(userId);
        var row = await _context.Set<EditorPresenceDTO>()
            .FirstOrDefaultAsync(p => p.SessionId == sessionId && p.UserId == userId, ct);
        if (row is null)
            return;

        _context.Remove(row);
        await _context.SaveChangesAsync(ct);
        _context.ChangeTracker.Clear();
    }

    public async Task<IReadOnlyList<EditorPresenceDTO>> ListActiveAsync(
        IReadOnlyCollection<Guid>? nodeIds, DateTime seenSinceUtc, CancellationToken ct = default)
    {
        var rows = _context.Set<EditorPresenceDTO>().AsNoTracking().Where(p => p.LastSeenUtc >= seenSinceUtc);
        // The rows carry no site: only those on an item the current site can see count (the node set is site-filtered).
        if (_context.SiteFilterEnabled)
            rows = rows.Where(p => _context.Set<ContentNode>().Any(n => n.Id == p.NodeId));
        // Nobody edits an item in the recycle bin, or one in the tree of a page there.
        rows = rows.Where(p => !_context.Set<ContentNode>().Any(n => n.IsDeleted && (n.Id == p.NodeId || n.Id == p.RootNodeId)));
        if (nodeIds is not null)
        {
            if (nodeIds.Count == 0)
                return [];
            rows = rows.Where(p => nodeIds.Contains(p.NodeId)
                                   || (p.RootNodeId != null && nodeIds.Contains(p.RootNodeId.Value)));
        }

        return await rows.OrderBy(p => p.StartedUtc).ThenBy(p => p.SessionId).ToListAsync(ct);
    }

    public async Task<int> PruneAsync(DateTime beforeUtc, CancellationToken ct = default)
    {
        var removed = 0;
        while (true)
        {
            var batch = await _context.Set<EditorPresenceDTO>()
                .Where(p => p.LastSeenUtc < beforeUtc)
                .OrderBy(p => p.LastSeenUtc)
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

    public async Task<IReadOnlyList<EditorPresenceDTO>> ListForUserAsync(string userId, CancellationToken ct = default)
        => await _context.Set<EditorPresenceDTO>().AsNoTracking()
            .Where(p => p.UserId == userId)
            .OrderBy(p => p.StartedUtc).ThenBy(p => p.SessionId)
            .ToListAsync(ct);

    public async Task<int> DeleteForUserAsync(string userId, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(userId);
        var rows = await _context.Set<EditorPresenceDTO>().Where(p => p.UserId == userId).ToListAsync(ct);
        if (rows.Count == 0)
            return 0;
        _context.RemoveRange(rows);
        await _context.SaveChangesAsync(ct);
        _context.ChangeTracker.Clear();
        return rows.Count;
    }
}
