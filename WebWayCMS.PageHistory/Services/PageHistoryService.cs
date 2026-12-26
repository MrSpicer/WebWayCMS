using Microsoft.EntityFrameworkCore;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Lifecycle;
using WebWayCMS.Data.Services.PageSets;
using WebWayCMS.Data.Services.Variants;

namespace WebWayCMS.Data.Services;

/// <inheritdoc cref="IPageHistoryService"/>
public sealed class PageHistoryService : IPageHistoryService
{
    private readonly CmsDbContext _context;
    private readonly IContentStore<PageDTO> _pageStore;
    private readonly PageZoneTree _tree;
    private readonly IPageHistoryRecorder _recorder;
    private readonly IPageSetService _pageSets;
    private readonly IContentStore<PageLayoutDTO>? _layoutStore;
    private readonly IContentLifecycle _lifecycle;
    private readonly IContentVariantScope _variantScope;

    /// <param name="layoutStore">The page layout store, for sets whose root is a page layout; null: pages only.</param>
    public PageHistoryService(
        CmsDbContext context,
        IContentStore<PageDTO> pageStore,
        PageZoneTree tree,
        IPageHistoryRecorder recorder,
        IPageSetService pageSets,
        IContentStore<PageLayoutDTO>? layoutStore = null,
        IContentLifecycle? lifecycle = null,
        IContentVariantScope? variantScope = null)
    {
        _context = context ?? throw new ArgumentNullException(nameof(context));
        _pageStore = pageStore ?? throw new ArgumentNullException(nameof(pageStore));
        _tree = tree ?? throw new ArgumentNullException(nameof(tree));
        _recorder = recorder ?? throw new ArgumentNullException(nameof(recorder));
        _pageSets = pageSets ?? throw new ArgumentNullException(nameof(pageSets));
        _layoutStore = layoutStore;
        _lifecycle = lifecycle ?? PassThroughContentLifecycle.Instance;
        _variantScope = variantScope ?? new ContentVariantScope();
    }

    /// <summary>The variant whose page-set history is read and written (the write variant), else default.</summary>
    private ContentVariant Variant => _variantScope.Current;

    // ─── recording ────────────────────────────────────────────────────────────

    public Task<PageSetSnapshot?> CaptureAsync(Guid pageNodeId, CancellationToken ct = default)
        => _recorder.RecordPublishedAsync(pageNodeId, "Published", ct);

    public Task<PageSetSnapshot?> RecordDraftAsync(Guid pageNodeId, string note, CancellationToken ct = default)
        => _recorder.RecordDraftAsync(pageNodeId, note, ct);

    // ─── reads ────────────────────────────────────────────────────────────────

    /// <summary>The entries of every page and page layout but those in the recycle bin (a restore brings their history back).</summary>
    private IQueryable<PageSetSnapshot> OutOfBin()
        => _context.Set<PageSetSnapshot>().Where(s => !_context.Set<ContentNode>().Any(n => n.Id == s.PageNodeId && n.IsDeleted));

    public Task<List<PageSetSnapshot>> ListAsync(Guid pageNodeId, CancellationToken ct = default)
        => Newest(OutOfBin()
                .AsNoTracking()
                .Include(s => s.Items)
                .Where(s => s.PageNodeId == pageNodeId
                         && s.Culture == Variant.Culture && s.Segment == Variant.Segment))
            .ToListAsync(ct);

    public async Task<(List<PageSetSnapshot> Entries, int TotalCount)> ListPageAsync(
        Guid pageNodeId, int skip, int take, CancellationToken ct = default)
    {
        skip = Math.Max(skip, 0);
        take = Math.Clamp(take, 1, IPageHistoryService.MaxPageSize);

        var snapshots = OutOfBin().AsNoTracking()
            .Where(s => s.PageNodeId == pageNodeId
                     && s.Culture == Variant.Culture && s.Segment == Variant.Segment);
        var total = await snapshots.CountAsync(ct);
        var entries = await Newest(snapshots.Include(s => s.Items))
            .Skip(skip)
            .Take(take + 1)
            .ToListAsync(ct);
        return (entries, total);
    }

    public Task<PageSetSnapshot?> GetAsync(Guid snapshotId, CancellationToken ct = default)
        => OutOfBin()
            .AsNoTracking()
            .Include(s => s.Items)
            // An entry has no site of its own: it is its page's (the node set is site-filtered).
            .Where(s => !_context.SiteFilterEnabled || _context.Set<ContentNode>().Any(n => n.Id == s.PageNodeId))
            .FirstOrDefaultAsync(s => s.Id == snapshotId, ct);

    public async Task<Guid?> GetLatestIdAsync(Guid pageNodeId, CancellationToken ct = default)
        => await Newest(OutOfBin()
                .Where(s => s.PageNodeId == pageNodeId
                         && s.Culture == Variant.Culture && s.Segment == Variant.Segment))
            .Select(s => (Guid?)s.Id)
            .FirstOrDefaultAsync(ct);

    public async Task<PageSetSnapshot?> GetPreviousAsync(PageSetSnapshot snapshot, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(snapshot);

        // Entries sharing the snapshot's timestamp are ordered by id exactly as ListAsync orders them (in the
        // database, whose uuid order need not match Guid.CompareTo), so the neighbour may be one of them.
        var tied = await Newest(OutOfBin()
                .Where(s => s.PageNodeId == snapshot.PageNodeId
                         && s.Culture == snapshot.Culture && s.Segment == snapshot.Segment
                         && s.CreatedUtc == snapshot.CreatedUtc))
            .Select(s => s.Id)
            .ToListAsync(ct);
        var next = tied.IndexOf(snapshot.Id) + 1;
        if (next > 0 && next < tied.Count)
            return await GetAsync(tied[next], ct);

        return await Newest(OutOfBin()
                .AsNoTracking()
                .Include(s => s.Items)
                .Where(s => s.PageNodeId == snapshot.PageNodeId
                         && s.Culture == snapshot.Culture && s.Segment == snapshot.Segment
                         && s.CreatedUtc < snapshot.CreatedUtc))
            .FirstOrDefaultAsync(ct);
    }

    /// <summary>Newest first: the order <see cref="ListAsync"/> and the neighbour lookups share.</summary>
    private static IQueryable<PageSetSnapshot> Newest(IQueryable<PageSetSnapshot> snapshots)
        => snapshots.OrderByDescending(s => s.CreatedUtc).ThenByDescending(s => s.Id);

    public async Task<PageSetState?> GetSnapshotStateAsync(Guid snapshotId, CancellationToken ct = default)
    {
        var snapshot = await GetAsync(snapshotId, ct);
        return snapshot == null ? null : await GetStateAsync(snapshot, ct);
    }

    /// <summary>The page and item versions a snapshot captured, or null when they no longer exist.</summary>
    private async Task<PageSetState?> GetStateAsync(PageSetSnapshot snapshot, CancellationToken ct)
    {
        // The Restrict FKs guarantee every referenced version exists while the snapshot does; a null here
        // would be a broken invariant — report the state as missing rather than crash the caller.
        var page = await _pageStore.GetVersionAsync(snapshot.PageVersionId, ct) as IVersionedContent
                   ?? await GetLayoutVersionAsync(snapshot.PageVersionId, ct);
        if (page == null)
            return null;

        var versionIds = snapshot.Items.Select(i => i.ItemVersionId).ToList();
        var items = await _context.Set<ContentZoneItemDTO>()
            .AsNoTracking()
            .Where(i => versionIds.Contains(i.VersionId))
            .ToListAsync(ct);
        return new PageSetState(page, items);
    }

    public async Task<List<PageSetSnapshot>> GetSnapshotsReferencingVersionAsync(Guid versionId, CancellationToken ct = default)
    {
        var viaItems = _context.Set<PageSetSnapshotItem>()
            .Where(i => i.ItemVersionId == versionId)
            .Select(i => i.SnapshotId);

        return await _context.Set<PageSetSnapshot>()
            .AsNoTracking()
            .Where(s => s.PageVersionId == versionId || viaItems.Contains(s.Id))
            .OrderByDescending(s => s.CreatedUtc)
            .ThenByDescending(s => s.Id)
            .ToListAsync(ct);
    }

    public async Task<PageSetSnapshotReference?> FindAsync(Guid snapshotId, CancellationToken ct = default)
        => await GetAsync(snapshotId, ct) is { } snapshot
            ? new PageSetSnapshotReference(snapshot.PageNodeId, snapshot.PageVersionId, new ContentVariant(snapshot.Culture, snapshot.Segment))
            : null;

    public async Task<ContentReadSnapshot?> GetReadSnapshotAsync(Guid snapshotId, CancellationToken ct = default)
    {
        var snapshot = await GetAsync(snapshotId, ct);
        if (snapshot == null)
            return null;

        // Every item that has ever sat in the page's tree is governed, so one added after the snapshot
        // (not captured) reads nothing instead of its published version.
        var zoneIds = await _tree.GetZoneTreeNodeIdsAsync(snapshot.PageNodeId, ct);
        var treeItemNodeIds = await _context.Set<ContentZoneItemDTO>()
            .AsNoTracking()
            .Where(ZoneRelations.InZones(zoneIds))
            .Select(i => i.Version.NodeId)
            .Distinct()
            .ToListAsync(ct);

        var governed = treeItemNodeIds
            .Concat(snapshot.Items.Select(i => i.ItemNodeId))
            .Append(snapshot.PageNodeId)
            .Distinct()
            .ToArray();
        var versions = snapshot.Items.Select(i => i.ItemVersionId)
            .Append(snapshot.PageVersionId)
            .ToArray();
        return new ContentReadSnapshot(governed, versions);
    }

    // ─── writes ───────────────────────────────────────────────────────────────

    public async Task<bool> DeleteAsync(Guid snapshotId, CancellationToken ct = default)
    {
        var snapshot = await _context.Set<PageSetSnapshot>()
            .Include(s => s.Items)
            .FirstOrDefaultAsync(s => s.Id == snapshotId, ct);
        if (snapshot == null)
            return false;

        _context.Set<PageSetSnapshot>().Remove(snapshot);
        await _context.SaveChangesAsync(ct);
        return true;
    }

    public async Task<(bool Success, string? ErrorMessage)> RevertAsync(
        Guid snapshotId, string expectedStateToken, RestorableMetadata restorableMetadata, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(restorableMetadata);

        var snapshot = await GetAsync(snapshotId, ct);
        if (snapshot == null)
            return (false, IPageHistoryService.NotFoundMessage);

        return await _lifecycle.RunAsync(
            await _pageSets.RootOperationAsync(ContentLifecycleAction.Revert, snapshot.PageNodeId, ct),
            c => RevertCoreAsync(snapshot, expectedStateToken, restorableMetadata, c),
            reason => (false, (string?)reason), ct);
    }

    private async Task<(bool Success, string? ErrorMessage)> RevertCoreAsync(
        PageSetSnapshot snapshot, string expectedStateToken, RestorableMetadata restorableMetadata, CancellationToken ct)
    {
        using var _ = _variantScope.Use(new ContentVariant(snapshot.Culture, snapshot.Segment));
        var current = await _pageSets.GetCurrentStateAsync(snapshot.PageNodeId, ct);
        if (current == null)
            return (false, IPageHistoryService.NotFoundMessage);

        if (PageSetEquality.StateToken(current.Page, current.Items) != expectedStateToken)
            return (false, IPageHistoryService.StaleStateMessage);

        var target = await GetStateAsync(snapshot, ct);
        if (target == null)
            return (false, IPageHistoryService.NotFoundMessage);

        // The entry records only the variant's active items: one the variant already had its own version of when the
        // entry was taken (created no later than it) was removed in the variant then, so it stays off the page.
        var takenUtc = snapshot.CreatedUtc;
        return await _pageSets.RestoreAsync(new PageSetRestore(current, target.Page, target.Items,
            q => q.InVariant(Variant).Where(i => i.Version.CreatedUtc <= takenUtc), restorableMetadata,
            ChangeSetKind.Restore, $"Reverted to page history from {snapshot.CreatedUtc:yyyy-MM-dd HH:mm} UTC"), ct);
    }

    private async Task<PageLayoutDTO?> GetLayoutVersionAsync(Guid versionId, CancellationToken ct)
        => _layoutStore == null ? null : await _layoutStore.GetVersionAsync(versionId, ct);
}
