using Microsoft.EntityFrameworkCore;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Lifecycle;
using WebWayCMS.Data.Services.Permissions;
using WebWayCMS.Data.Services.Variants;

namespace WebWayCMS.Data.Services.PageSets;

/// <inheritdoc cref="IPageSetService"/>
public sealed class PageSetService : IPageSetService
{
    private const string ItemTypeKey = "contentzoneitems";

    private readonly CmsDbContext _context;
    private readonly IContentStore<PageDTO> _pageStore;
    private readonly IContentStore<ContentZoneItemDTO> _itemStore;
    private readonly PageZoneTree _tree;
    private readonly IPageSetRecorder _recorder;
    private readonly IChangeSetScope _changeSetScope;
    private readonly ICmsTransaction _transaction;
    private readonly IContentStore<PageLayoutDTO>? _layoutStore;
    private readonly IContentLifecycle _lifecycle;
    private readonly IContentVariantScope _variantScope;
    private readonly IContentFieldGuard? _fields;

    /// <param name="fields">Refuses a revert that changes a field the actor may not edit; null checks no field.</param>
    /// <param name="layoutStore">The page layout store, for sets whose root is a page layout; null: pages only.</param>
    public PageSetService(
        CmsDbContext context,
        IContentStore<PageDTO> pageStore,
        IContentStore<ContentZoneItemDTO> itemStore,
        PageZoneTree tree,
        IPageSetRecorder recorder,
        IChangeSetScope changeSetScope,
        ICmsTransaction transaction,
        IContentStore<PageLayoutDTO>? layoutStore = null,
        IContentLifecycle? lifecycle = null,
        IContentVariantScope? variantScope = null,
        IContentFieldGuard? fields = null)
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
        _fields = fields;
    }

    /// <summary>The variant whose drafts are read and written.</summary>
    private ContentVariant Variant => _variantScope.Current;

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

    public async Task<(bool Success, string? ErrorMessage)> DiscardUnpublishedChangesAsync(Guid pageNodeId, CancellationToken ct = default)
        => await _lifecycle.RunAsync(
            await RootOperationAsync(ContentLifecycleAction.Discard, pageNodeId, ct),
            c => DiscardUnpublishedChangesCoreAsync(pageNodeId, c),
            reason => (false, (string?)reason), ct);

    public async Task<ContentOperation> RootOperationAsync(ContentLifecycleAction action, Guid rootNodeId, CancellationToken ct = default)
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
            return (false, IPageSetService.NotPublishedMessage);

        // A published page always has a current draft (the published row itself, or a newer draft); a null
        // would be a broken invariant — refuse rather than crash.
        var current = await GetCurrentStateAsync(pageNodeId, ct);
        if (current == null)
            return (false, IPageSetService.NotFoundMessage);

        var liveItems = await _tree.GetOwnLiveTreeItemsAsync(pageNodeId, ct);

        // What went live already passed metadata validation, so it is restored verbatim.
        // A widget with a published version of the variant's own that is not in the live set is removed live.
        return await RestoreCoreAsync(new PageSetRestore(current, live, liveItems, q => q.Published(Variant),
            (_, historical, _) => historical, ChangeSetKind.Discard, "Discarded unpublished changes"), ct);
    }

    public Task<(bool Success, string? ErrorMessage)> RestoreAsync(PageSetRestore restore, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(restore);
        return RestoreCoreAsync(restore, ct);
    }

    /// <summary>
    /// Writes <paramref name="restore"/>'s root and items over the current drafts as new
    /// versions, in one transaction under one change set with its note: the page and each
    /// target item get the target content and placement (equal ones are skipped), and every other item in
    /// the tree becomes an inactive draft. In a translation, an item the variant had no version of its own of in the
    /// target state (none matched by its OwnAtTarget) instead gets its live fallback back. On success,
    /// reports the change to the page-set change handlers.
    /// </summary>
    private async Task<(bool Success, string? ErrorMessage)> RestoreCoreAsync(PageSetRestore restore, CancellationToken ct)
    {
        var (current, targetPage, targetItems, ownAtTarget, restorableMetadata, kind, note) = restore;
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
                 ?? await ApplyItemsAsync(
                     current.Items, targetItems, currentByNode, fallbacks, restorableMetadata,
                     new ContentOperation(
                         kind == ChangeSetKind.Discard ? ContentLifecycleAction.Discard : ContentLifecycleAction.Revert,
                         ItemTypeKey, RootNodeId: pageNodeId), token);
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

        if (await FieldRefusalAsync(current, reverted, ct) is { } refused)
            return refused;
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

        if (await FieldRefusalAsync(current, reverted, ct) is { } refused)
            return refused;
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

    private async Task<PageLayoutDTO?> GetLayoutCurrentDraftAsync(Guid nodeId, CancellationToken ct)
        => _layoutStore == null ? null : await _layoutStore.GetCurrentDraftAsync(nodeId, ct);

    private async Task<string?> ApplyItemsAsync(
        List<ContentZoneItemDTO> currentItems,
        List<ContentZoneItemDTO> targetItems,
        Dictionary<Guid, ContentZoneItemDTO> currentByNode,
        Dictionary<Guid, ContentZoneItemDTO> fallbacks,
        RestorableMetadata restorableMetadata,
        ContentOperation operation,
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

            // The restore is an action on the page or layout; each widget it changes is checked on its own.
            var item = operation with { NodeId = existing.Version.NodeId, ComponentKey = reverted.ComponentName };
            if ((await _lifecycle.CheckItemAsync(item, ct) ?? await FieldRefusalAsync(existing, reverted, ct)) is { } refused)
                return refused;
            var save = await _itemStore.SaveDraftAsync(reverted, existing.Version.VersionNumber, ct);
            if (!save.Success)
                return save.ErrorMessage;
        }

        return null;
    }

    /// <summary>The field guard's refusal of turning <paramref name="current"/> into <paramref name="reverted"/>.</summary>
    private async Task<string?> FieldRefusalAsync(IVersionedContent current, IVersionedContent reverted, CancellationToken ct)
    {
        if (_fields == null)
            return null;
        var nodeId = current.Version.NodeId;
        var contentType = await _context.Set<ContentNode>().AsNoTracking()
            .Where(n => n.Id == nodeId)
            .Select(n => n.ContentTypeKey)
            .FirstOrDefaultAsync(ct);
        return contentType == null ? null : await _fields.RefusalAsync(contentType, nodeId, current, reverted, ct);
    }
}
