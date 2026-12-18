using Microsoft.EntityFrameworkCore;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Lifecycle;
using WebWayCMS.Data.Services.Variants;

namespace WebWayCMS.Data.Services;

/// <inheritdoc cref="IPageHistoryService"/>
public sealed class PageHistoryService : IPageHistoryService
{
    private readonly CmsDbContext _context;
    private readonly IContentStore<PageDTO> _pageStore;
    private readonly IContentStore<ContentZoneItemDTO> _itemStore;
    private readonly PageZoneTree _tree;
    private readonly IPageHistoryRecorder _recorder;
    private readonly IChangeSetScope _changeSetScope;
    private readonly ICmsTransaction _transaction;
    private readonly IContentStore<PageLayoutDTO>? _layoutStore;
    private readonly IContentLifecycle _lifecycle;
    private readonly IContentVariantScope _variantScope;

    /// <param name="layoutStore">The page layout store, for sets whose root is a page layout; null: pages only.</param>
    public PageHistoryService(
        CmsDbContext context,
        IContentStore<PageDTO> pageStore,
        IContentStore<ContentZoneItemDTO> itemStore,
        PageZoneTree tree,
        IPageHistoryRecorder recorder,
        IChangeSetScope changeSetScope,
        ICmsTransaction transaction,
        IContentStore<PageLayoutDTO>? layoutStore = null,
        IContentLifecycle? lifecycle = null,
        IContentVariantScope? variantScope = null)
    {
        _context = context ?? throw new ArgumentNullException(nameof(context));
        _pageStore = pageStore ?? throw new ArgumentNullException(nameof(pageStore));
        _itemStore = itemStore ?? throw new ArgumentNullException(nameof(itemStore));
        _tree = tree ?? throw new ArgumentNullException(nameof(tree));
        _recorder = recorder ?? throw new ArgumentNullException(nameof(recorder));
        _changeSetScope = changeSetScope ?? throw new ArgumentNullException(nameof(changeSetScope));
        _transaction = transaction ?? throw new ArgumentNullException(nameof(transaction));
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

    public Task<List<PageSetSnapshot>> ListAsync(Guid pageNodeId, CancellationToken ct = default)
        => Newest(_context.Set<PageSetSnapshot>()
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

        var snapshots = _context.Set<PageSetSnapshot>().AsNoTracking()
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
        => _context.Set<PageSetSnapshot>()
            .AsNoTracking()
            .Include(s => s.Items)
            .FirstOrDefaultAsync(s => s.Id == snapshotId, ct);

    public async Task<Guid?> GetLatestIdAsync(Guid pageNodeId, CancellationToken ct = default)
        => await Newest(_context.Set<PageSetSnapshot>()
                .Where(s => s.PageNodeId == pageNodeId
                         && s.Culture == Variant.Culture && s.Segment == Variant.Segment))
            .Select(s => (Guid?)s.Id)
            .FirstOrDefaultAsync(ct);

    public async Task<PageSetSnapshot?> GetPreviousAsync(PageSetSnapshot snapshot, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(snapshot);

        // Entries sharing the snapshot's timestamp are ordered by id exactly as ListAsync orders them (in the
        // database, whose uuid order need not match Guid.CompareTo), so the neighbour may be one of them.
        var tied = await Newest(_context.Set<PageSetSnapshot>()
                .Where(s => s.PageNodeId == snapshot.PageNodeId
                         && s.Culture == snapshot.Culture && s.Segment == snapshot.Segment
                         && s.CreatedUtc == snapshot.CreatedUtc))
            .Select(s => s.Id)
            .ToListAsync(ct);
        var next = tied.IndexOf(snapshot.Id) + 1;
        if (next > 0 && next < tied.Count)
            return await GetAsync(tied[next], ct);

        return await Newest(_context.Set<PageSetSnapshot>()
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

    public async Task<PageSetState?> GetCurrentStateAsync(Guid pageNodeId, CancellationToken ct = default)
    {
        var page = await _pageStore.GetCurrentDraftAsync(pageNodeId, ct) as IVersionedContent
                   ?? await GetLayoutCurrentDraftAsync(pageNodeId, ct);
        if (page == null)
            return null;

        var zoneIds = await _tree.GetZoneTreeNodeIdsAsync(pageNodeId, ct);
        var items = await _tree.OwnCurrentDraftItems()
            .Where(ZoneRelations.InZones(zoneIds))
            .ToListAsync(ct);
        return new PageSetState(page, items);
    }

    public async Task<string?> GetDraftStateTokenAsync(Guid pageNodeId, CancellationToken ct = default)
    {
        var state = await GetCurrentStateAsync(pageNodeId, ct);
        return state == null ? null : PageSetEquality.StateToken(state.Page, state.Items);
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

    public async Task<HashSet<Guid>> GetPagesWithUnpublishedChangesAsync(IEnumerable<Guid> pageNodeIds, CancellationToken ct = default)
    {
        var ids = pageNodeIds.ToList();
        if (ids.Count == 0)
            return [];

        var pending = await _tree.GetPagesWithPendingZoneChangesAsync(ids, ct);

        var pages = await _tree.GetRootDraftsAndPublishedAsync(ids, ct);
        var published = pages
            .Where(p => p.Version.State == ContentVersionState.Published)
            .ToDictionary(p => p.Version.NodeId);

        // A root draft (page or page layout) that is not live, or that differs from the live one by content, is a
        // change. (A draft equal to the live one — left by a discard or a revert — is not.)
        foreach (var draft in pages.Where(p => p.Version.IsCurrentDraft))
        {
            if (!published.TryGetValue(draft.Version.NodeId, out var live) || !PageSetEquality.RootsEqual(live, draft))
                pending.Add(draft.Version.NodeId);
        }

        return pending;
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
            await RootOperationAsync(ContentLifecycleAction.Revert, snapshot.PageNodeId, ct),
            c => RevertCoreAsync(snapshot, expectedStateToken, restorableMetadata, c),
            reason => (false, (string?)reason), ct);
    }

    private async Task<(bool Success, string? ErrorMessage)> RevertCoreAsync(
        PageSetSnapshot snapshot, string expectedStateToken, RestorableMetadata restorableMetadata, CancellationToken ct)
    {
        using var _ = _variantScope.Use(new ContentVariant(snapshot.Culture, snapshot.Segment));
        var current = await GetCurrentStateAsync(snapshot.PageNodeId, ct);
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
        return await ApplyAndRecordAsync(current, target.Page, target.Items,
            q => q.InVariant(Variant).Where(i => i.Version.CreatedUtc <= takenUtc), restorableMetadata,
            ChangeSetKind.Restore, $"Reverted to page history from {snapshot.CreatedUtc:yyyy-MM-dd HH:mm} UTC", ct);
    }

    public async Task<(bool Success, string? ErrorMessage)> DiscardUnpublishedChangesAsync(Guid pageNodeId, CancellationToken ct = default)
        => await _lifecycle.RunAsync(
            await RootOperationAsync(ContentLifecycleAction.Discard, pageNodeId, ct),
            c => DiscardUnpublishedChangesCoreAsync(pageNodeId, c),
            reason => (false, (string?)reason), ct);

    /// <summary>A revert or discard of the set rooted at <paramref name="rootNodeId"/>, under the root's content type.</summary>
    private async Task<ContentOperation> RootOperationAsync(ContentLifecycleAction action, Guid rootNodeId, CancellationToken ct)
    {
        var typeKey = await _context.Set<ContentNode>()
            .Where(n => n.Id == rootNodeId)
            .Select(n => n.ContentTypeKey)
            .FirstOrDefaultAsync(ct);
        return new ContentOperation(action, typeKey ?? string.Empty, rootNodeId);
    }

    private async Task<(bool Success, string? ErrorMessage)> DiscardUnpublishedChangesCoreAsync(Guid pageNodeId, CancellationToken ct)
    {
        var live = await _tree.GetRootPublishedAsync(pageNodeId, ct);
        if (live == null)
            return (false, IPageHistoryService.NotPublishedMessage);

        // A published page always has a current draft (the published row itself, or a newer draft); a null
        // would be a broken invariant — refuse rather than crash.
        var current = await GetCurrentStateAsync(pageNodeId, ct);
        if (current == null)
            return (false, IPageHistoryService.NotFoundMessage);

        var liveItems = await _tree.GetOwnLiveTreeItemsAsync(pageNodeId, ct);

        // What went live already passed metadata validation, so it is restored verbatim.
        // A widget with a published version of the variant's own that is not in the live set is removed live.
        return await ApplyAndRecordAsync(current, live, liveItems, q => q.Published(Variant), (_, historical, _) => historical,
            ChangeSetKind.Discard, "Discarded unpublished changes", ct);
    }

    /// <summary>
    /// Writes <paramref name="targetPage"/> and <paramref name="targetItems"/> over the current drafts as new
    /// versions, in one transaction under one change set noted <paramref name="note"/>: the page and each
    /// target item get the target content and placement (equal ones are skipped), and every other item in
    /// the tree becomes an inactive draft. In a translation, an item the variant had no version of its own of in the
    /// target state (none matched by <paramref name="ownAtTarget"/>) instead gets its live fallback back. On success,
    /// records the result as a Draft history entry.
    /// </summary>
    private async Task<(bool Success, string? ErrorMessage)> ApplyAndRecordAsync(
        PageSetState current, IVersionedContent targetPage, List<ContentZoneItemDTO> targetItems,
        Func<IQueryable<ContentZoneItemDTO>, IQueryable<ContentZoneItemDTO>> ownAtTarget,
        RestorableMetadata restorableMetadata, ChangeSetKind kind, string note, CancellationToken ct)
    {
        var pageNodeId = current.Page.Version.NodeId;
        var currentByNode = current.Items.ToDictionary(i => i.Version.NodeId);
        var treeZoneIds = (await _tree.GetZoneTreeNodeIdsAsync(pageNodeId, ct)).ToHashSet();

        // Validate before writing anything: every target widget must still exist in this page's tree.
        foreach (var target in targetItems)
        {
            if (!currentByNode.ContainsKey(target.Version.NodeId) || !treeZoneIds.Contains(target.ContentZoneNodeId))
                return (false, "A zone or widget in this history entry no longer exists on the page; nothing was reverted.");
        }

        var targetNodeIds = targetItems.Select(i => i.Version.NodeId).ToHashSet();
        var fallbacks = await LiveFallbacksAsync(
            current.Items.Select(i => i.Version.NodeId).Where(id => !targetNodeIds.Contains(id)).ToList(), ownAtTarget, ct);

        string? error = null;

        using var changeSet = _changeSetScope.Begin(kind, pageNodeId, note);
        using var changeNote = _changeSetScope.UseChangeNote(note);
        await _transaction.RunAsync(async token =>
        {
            error = await ApplyPageAsync(current.Page, targetPage, token)
                 ?? await ApplyItemsAsync(current.Items, targetItems, currentByNode, fallbacks, restorableMetadata, token);
            return error == null;
        }, ct);

        if (error != null)
            return (false, error);

        await _recorder.RecordDraftAsync(pageNodeId, note, ct);
        return (true, null);
    }

    /// <summary>
    /// In a non-default variant, the version the variant's visitors see for each of <paramref name="nodeIds"/> when the
    /// variant has none of its own: the published version of the first fallback (<see cref="ContentVariantFallback"/>)
    /// that has one. A widget the translation started from its fallback after the target state (a discard's live set,
    /// a reverted entry) goes back to that, instead of being taken off the translated page. A node the variant already
    /// had a version of its own of in the target state (<paramref name="ownAtTarget"/>) is left out: it was removed
    /// in the translation, so it stays removed. Empty in the default.
    /// </summary>
    private async Task<Dictionary<Guid, ContentZoneItemDTO>> LiveFallbacksAsync(
        List<Guid> nodeIds, Func<IQueryable<ContentZoneItemDTO>, IQueryable<ContentZoneItemDTO>> ownAtTarget, CancellationToken ct)
    {
        var fallbacks = new Dictionary<Guid, ContentZoneItemDTO>();
        if (nodeIds.Count == 0 || Variant == ContentVariant.Default)
            return fallbacks;

        var ownNodeIds = await ownAtTarget(_context.Set<ContentZoneItemDTO>().AsNoTracking())
            .Where(i => nodeIds.Contains(i.Version.NodeId))
            .Select(i => i.Version.NodeId)
            .Distinct()
            .ToListAsync(ct);
        nodeIds = nodeIds.Except(ownNodeIds).ToList();
        if (nodeIds.Count == 0)
            return fallbacks;

        foreach (var variant in ContentVariantFallback.After(Variant, _context.SiteCultures))
        {
            var published = await _context.Set<ContentZoneItemDTO>()
                .AsNoTracking()
                .Published(variant)
                .Where(i => nodeIds.Contains(i.Version.NodeId))
                .ToListAsync(ct);
            foreach (var item in published)
                fallbacks.TryAdd(item.Version.NodeId, item);
        }
        return fallbacks;
    }

    /// <summary>Writes the target root's content over the current one as a new draft (nothing when they are equal).</summary>
    private async Task<string?> ApplyPageAsync(IVersionedContent current, IVersionedContent target, CancellationToken ct)
    {
        if (PageSetEquality.RootsEqual(current, target))
            return null;

        return (current, target) switch
        {
            (PageDTO page, PageDTO targetPage) => await ApplyPageAsync(page, targetPage, ct),
            (PageLayoutDTO layout, PageLayoutDTO targetLayout) => await ApplyLayoutAsync(layout, targetLayout, ct),
            _ => "This history entry belongs to different content; nothing was reverted."
        };
    }

    private async Task<string?> ApplyPageAsync(PageDTO current, PageDTO target, CancellationToken ct)
    {
        var reverted = current with
        {
            ControllerName = target.ControllerName,
            ViewName = target.ViewName,
            ConfigurationJson = target.ConfigurationJson,
            Version = RevertedVersion(current.Version, target.Version)
        };

        var save = await _pageStore.SaveDraftAsync(reverted, current.Version.VersionNumber, ct);
        return save.Success ? null : save.ErrorMessage;
    }

    private async Task<string?> ApplyLayoutAsync(PageLayoutDTO current, PageLayoutDTO target, CancellationToken ct)
    {
        var reverted = current with
        {
            ViewName = target.ViewName,
            Version = RevertedVersion(current.Version, target.Version)
        };

        // A layout root was loaded through the layout store, so it is registered.
        var save = await _layoutStore!.SaveDraftAsync(reverted, current.Version.VersionNumber, ct);
        return save.Success ? null : save.ErrorMessage;
    }

    /// <summary>The current version carrying the target's editor-controlled shared fields and relations.</summary>
    private static ContentVersion RevertedVersion(ContentVersion current, ContentVersion target)
    {
        var version = current with
        {
            Title = target.Title,
            Slug = target.Slug,
            PublishStartUtc = target.PublishStartUtc,
            PublishEndUtc = target.PublishEndUtc,
            CustomFields = target.CustomFields.Select(c => c with { }).ToList()
        };
        version.ReplaceAllRelationsFrom(target.Relations);
        return version;
    }

    private async Task<PageLayoutDTO?> GetLayoutVersionAsync(Guid versionId, CancellationToken ct)
        => _layoutStore == null ? null : await _layoutStore.GetVersionAsync(versionId, ct);

    private async Task<PageLayoutDTO?> GetLayoutCurrentDraftAsync(Guid nodeId, CancellationToken ct)
        => _layoutStore == null ? null : await _layoutStore.GetCurrentDraftAsync(nodeId, ct);

    private async Task<string?> ApplyItemsAsync(
        List<ContentZoneItemDTO> currentItems,
        List<ContentZoneItemDTO> targetItems,
        Dictionary<Guid, ContentZoneItemDTO> currentByNode,
        Dictionary<Guid, ContentZoneItemDTO> fallbacks,
        RestorableMetadata restorableMetadata,
        CancellationToken ct)
    {
        var writes = new List<(ContentZoneItemDTO Current, ContentZoneItemDTO Target)>();

        foreach (var target in targetItems)
        {
            var existing = currentByNode[target.Version.NodeId];
            var reverted = existing with
            {
                ComponentName = target.ComponentName,
                ComponentPropertiesJson = target.ComponentPropertiesJson,
                MetadataJson = restorableMetadata(target.ComponentName, target.MetadataJson, existing.MetadataJson) ?? "{}",
                IsActive = true,
                Version = existing.Version with { }
            };
            // The target's relations include its placement (Zone + ordinal), so this also moves it back.
            reverted.Version.ReplaceAllRelationsFrom(target.Version.Relations);
            writes.Add((existing, reverted));
        }

        // A translation's widget that the target state showed through its fallback gets the fallback's live content,
        // placement and active state back (the translated page shows what its visitors saw before the edit).
        foreach (var extra in currentItems.Where(i => fallbacks.ContainsKey(i.Version.NodeId)))
        {
            var fallback = fallbacks[extra.Version.NodeId];
            var restored = extra with
            {
                ComponentName = fallback.ComponentName,
                ComponentPropertiesJson = fallback.ComponentPropertiesJson,
                MetadataJson = fallback.MetadataJson,
                IsActive = fallback.IsActive,
                Version = extra.Version with { }
            };
            restored.Version.ReplaceAllRelationsFrom(fallback.Version.Relations);
            writes.Add((extra, restored));
        }

        // Everything else in the tree is taken off the page as an inactive draft (never deleted). One that
        // would share an ordinal with a restored widget moves to the end of its zone, so a later restore of
        // it never collides.
        var targetNodeIds = targetItems.Select(i => i.Version.NodeId).Concat(fallbacks.Keys).ToHashSet();
        var placed = targetItems.Concat(fallbacks.Values).ToList();
        var takenOrdinals = placed.Select(i => (i.ContentZoneNodeId, i.Ordinal)).ToHashSet();
        var lastOrdinal = currentItems.Concat(placed)
            .GroupBy(i => i.ContentZoneNodeId)
            .ToDictionary(g => g.Key, g => g.Max(i => i.Ordinal));
        foreach (var extra in currentItems
                     .Where(i => !targetNodeIds.Contains(i.Version.NodeId))
                     .OrderBy(i => i.ContentZoneNodeId)
                     .ThenBy(i => i.Ordinal))
        {
            var ordinal = takenOrdinals.Contains((extra.ContentZoneNodeId, extra.Ordinal))
                ? lastOrdinal[extra.ContentZoneNodeId] += 1
                : extra.Ordinal;
            writes.Add((extra, ZoneRelations.Placed(extra with { IsActive = false }, extra.ContentZoneNodeId, ordinal)));
        }

        foreach (var (existing, reverted) in writes)
        {
            if (PageSetEquality.ItemsEqual(existing, reverted))
                continue;

            var save = await _itemStore.SaveDraftAsync(reverted, existing.Version.VersionNumber, ct);
            if (!save.Success)
                return save.ErrorMessage;
        }

        return null;
    }
}
