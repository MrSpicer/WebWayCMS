using Microsoft.EntityFrameworkCore;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Hooks;

namespace WebWayCMS.Data.Services;

/// <summary>
/// Keeps page history whole while versions are deleted. An entry missing one of its versions could no longer be
/// previewed or reverted faithfully, so a user can't delete a captured version while its entry exists, and deleting
/// a whole item or variant takes the entries that captured it along.
/// </summary>
public sealed class PageHistoryVersionHook : IContentVersionDeletionHook
{
    private readonly CmsDbContext _context;

    public PageHistoryVersionHook(CmsDbContext context)
        => _context = context ?? throw new ArgumentNullException(nameof(context));

    /// <summary>Why a version delete was refused: a page-history entry still captures that version.</summary>
    public static string VersionInHistory(PageSetSnapshot snapshot)
        => $"This version is part of the page history entry from {snapshot.CreatedUtc:yyyy-MM-dd HH:mm} UTC. Delete that history entry first.";

    public async Task<string?> RefuseAsync(Guid versionId, CancellationToken ct = default)
        => await Referencing([versionId]).AsNoTracking()
            .OrderByDescending(s => s.CreatedUtc)
            .ThenByDescending(s => s.Id)
            .FirstOrDefaultAsync(ct) is { } newest
            ? VersionInHistory(newest)
            : null;

    public async Task DeletingAsync(IReadOnlyCollection<Guid> versionIds, CancellationToken ct = default)
        => _context.Set<PageSetSnapshot>().RemoveRange(await Referencing(versionIds).Include(s => s.Items).ToListAsync(ct));

    private IQueryable<PageSetSnapshot> Referencing(IReadOnlyCollection<Guid> versionIds)
    {
        var viaItems = _context.Set<PageSetSnapshotItem>().Where(i => versionIds.Contains(i.ItemVersionId)).Select(i => i.SnapshotId);
        return _context.Set<PageSetSnapshot>().Where(s => versionIds.Contains(s.PageVersionId) || viaItems.Contains(s.Id));
    }
}
