using Microsoft.EntityFrameworkCore;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Caching;
using WebWayCMS.Data.Services.Lifecycle;
using WebWayCMS.Data.Services.PageSets;
using WebWayCMS.Data.Services.Permissions;
using WebWayCMS.Data.Services.Review;
using WebWayCMS.Data.Services.Variants;

namespace WebWayCMS.Data.Services;

/// <summary>
/// Manages content zones: item resolution, owned zones (a page's or container item's slots), and item
/// writes. The structure is relations: an item's version sits in a zone through its
/// <see cref="ZoneRelations.Zone"/> relation (with its ordinal), and an owned zone's version names its
/// owner and slot through <see cref="ZoneRelations.Owner"/>; an owned zone's node id is deterministic
/// (<see cref="ZoneNodeIds"/>), so concurrent first renders can't create it twice.
/// Zone and item versioning is delegated to the generic <see cref="IContentStore{T}"/>. Every zone belongs to a
/// root — a page or a page layout (any owner that is not a zone item; the "page" in the member names) — directly or
/// through nested zones. Items are written as drafts and go live only when their root is published
/// (<see cref="PublishPageZonesAsync"/>). A zone with no owner (a global zone of an older release) can't take new
/// widgets.
/// </summary>
public sealed class ContentZoneService : IContentZoneService
{
    private readonly Serilog.ILogger _logger = Serilog.Log.ForContext<ContentZoneService>();

    private readonly CmsDbContext _context;
    private readonly IContentStore<ContentZoneDTO> _zoneStore;
    private readonly IContentStore<ContentZoneItemDTO> _itemStore;
    private readonly IContentReadContext _readContext;
    private readonly IChangeSetScope _changeSetScope;
    private readonly ICMSRouteService _routeService;
    private readonly PageZoneTree _tree;
    private readonly IPageSetRecorder _recorder;
    private readonly IContentReadCache? _readCache;
    // Built over the same scoped context (not injected): every zone write path shares its transaction semantics.
    private readonly ICmsTransaction _transaction;
    private readonly IContentLifecycle _lifecycle;
    private readonly IContentVariantScope _variantScope;
    private readonly IContentPermissionFilters? _readFilters;
    private readonly IContentDraftOpener? _draftOpener;

    /// <summary>The content type key of zone items (the lifecycle gate's key for item writes).</summary>
    internal const string ItemTypeKey = "contentzoneitems";

    /// <summary>The content type key of zones.</summary>
    public const string ZoneTypeKey = "contentzones";

    /// <summary>The change note of a widget renumbered because another widget moved past it.</summary>
    internal const string SiblingNote = "Position changed (moved by another widget)";

    /// <param name="readCache">
    /// Caches the published-mode zone/item reads (see <see cref="PublishedCachedAsync{TValue}"/>); null when
    /// caching is disabled.
    /// </param>
    /// <param name="lifecycle">
    /// The content lifecycle gate every public write runs through; null (unit tests) runs them ungated.
    /// </param>
    /// <param name="readFilters">Narrows the public site's, the admin's and MCP's item reads to what the user may view; null filters nothing.</param>
    /// <param name="draftOpener">Puts a page whose widgets changed back up for approval; null when nothing needs approval.</param>
    public ContentZoneService(
        CmsDbContext context,
        IContentStore<ContentZoneDTO> zoneStore,
        IContentStore<ContentZoneItemDTO> itemStore,
        IContentReadContext readContext,
        IChangeSetScope changeSetScope,
        ICMSRouteService routeService,
        PageZoneTree tree,
        IPageSetRecorder recorder,
        IContentReadCache? readCache = null,
        IContentLifecycle? lifecycle = null,
        IContentVariantScope? variantScope = null,
        IContentPermissionFilters? readFilters = null,
        IContentDraftOpener? draftOpener = null)
    {
        _readFilters = readFilters;
        _draftOpener = draftOpener;
        _context = context ?? throw new ArgumentNullException(nameof(context));
        _zoneStore = zoneStore ?? throw new ArgumentNullException(nameof(zoneStore));
        _itemStore = itemStore ?? throw new ArgumentNullException(nameof(itemStore));
        _readContext = readContext ?? throw new ArgumentNullException(nameof(readContext));
        _changeSetScope = changeSetScope ?? throw new ArgumentNullException(nameof(changeSetScope));
        _routeService = routeService ?? throw new ArgumentNullException(nameof(routeService));
        _tree = tree ?? throw new ArgumentNullException(nameof(tree));
        _recorder = recorder ?? throw new ArgumentNullException(nameof(recorder));
        _readCache = readCache;
        _transaction = new CmsTransaction(_context);
        _lifecycle = lifecycle ?? PassThroughContentLifecycle.Instance;
        _variantScope = variantScope ?? new ContentVariantScope();
    }

    /// <summary>The variant items (placement, active state, content) are read and written in.</summary>
    private ContentVariant Variant => _variantScope.Current;

    /// <summary>
    /// Zones and their ownership are invariant: their own store reads and writes always run in the default variant,
    /// whichever variant's items are being edited. Null when no variant scope is ambient (tests).
    /// </summary>
    private IDisposable UseDefaultZoneVariant() => _variantScope.Use(ContentVariant.Default);

    // ─── item resolution ──────────────────────────────────────────────────────

    public async Task<List<ContentZoneItemDTO>> GetItemsAsync(Guid zoneNodeId, CancellationToken ct = default)
    {
        var items = await PublishedCachedAsync(
            $"items:{zoneNodeId}",
            async token => await _context.Set<ContentZoneItemDTO>()
                .AsNoTracking()
                .AtReadContext(_readContext)
                .Where(ZoneRelations.InZone(zoneNodeId))
                .Where(i => i.IsActive)
                .OrderBy(ZoneRelations.ZoneOrdinal)
                .ToListAsync(token),
            ct);
        return await VisibleAsync(items, ct);
    }

    /// <summary>
    /// The items the public site's visitor, or the user of an admin or MCP read, may view (decided after the shared cache);
    /// all of them in any other scope.
    /// </summary>
    private async Task<List<ContentZoneItemDTO>> VisibleAsync(List<ContentZoneItemDTO> items, CancellationToken ct)
        => _readFilters is { } filters && (filters.IsPublic || filters.IsActive)
            ? await filters.VisibleAsync(ItemTypeKey, items, ct)
            : items;

    /// <summary>
    /// The zone's live items the user may not view, so a screen left them out: a position they send does not count them.
    /// Asked before the write's gate, inside which nothing is filtered.
    /// </summary>
    private async Task<IReadOnlySet<Guid>> HiddenItemsAsync(Guid zoneNodeId, CancellationToken ct)
    {
        if (_readFilters == null)
            return new HashSet<Guid>();
        var active = (await ZoneOrderAsync(zoneNodeId, ct)).Where(i => i.IsActive).ToList();
        using (_readFilters.Use())
        {
            var visible = (await _readFilters.VisibleAsync(ItemTypeKey, active, ct)).Select(i => i.Version.NodeId).ToHashSet();
            return active.Select(i => i.Version.NodeId).Where(id => !visible.Contains(id)).ToHashSet();
        }
    }

    // ─── zone reads ───────────────────────────────────────────────────────────

    public Task<ContentZoneDTO?> GetZoneByNodeAsync(Guid zoneNodeId, CancellationToken ct = default)
        => _zoneStore.GetAsync(zoneNodeId, ct);

    /// <summary>
    /// The one read-through for the zone reads: Published mode with a cache runs the load under
    /// <see cref="IContentReadCache"/>; anything else runs the load directly — including any read while a
    /// transaction is open (<see cref="CmsDbContext.HasOpenTransaction"/>): an in-transaction read may see
    /// uncommitted writes, and must see its own.
    /// </summary>
    private Task<TValue> PublishedCachedAsync<TValue>(
        string suffix, Func<CancellationToken, ValueTask<TValue>> load, CancellationToken ct)
        => _readContext.Mode == ContentReadMode.Published && _readCache != null && !_context.HasOpenTransaction
            ? _readCache.GetOrCreateAsync($"zonesvc:{suffix}:{_readContext.Variants.Key}:{_context.CurrentSiteId}", load, ct)
            : load(ct).AsTask();

    // ─── owned zones ──────────────────────────────────────────────────────────

    public async Task<OwnedZone?> GetByPageSlotAsync(Guid pageNodeId, string slotName, CancellationToken ct = default)
        => await _tree.ZoneOwners()
            .FirstOrDefaultAsync(a => a.ParentPageNodeId == pageNodeId && a.SlotName == slotName, ct);

    public async Task<(ContentZoneDTO Zone, OwnedZone Owner)> GetOrCreateByPageSlotAsync(Guid pageNodeId, string slotName, CancellationToken ct = default)
        => await GetOrCreateOwnedZoneAsync(await GetByPageSlotAsync(pageNodeId, slotName, ct), pageNodeId, slotName, ownerIsPage: true, ct);

    public async Task<OwnedZone?> GetByItemSlotAsync(Guid parentItemNodeId, string slotName, CancellationToken ct = default)
        => await _tree.ZoneOwners()
            .FirstOrDefaultAsync(a => a.ParentItemNodeId == parentItemNodeId && a.SlotName == slotName, ct);

    public async Task<(ContentZoneDTO Zone, OwnedZone Owner)> GetOrCreateByItemSlotAsync(Guid parentItemNodeId, string slotName, CancellationToken ct = default)
        => await GetOrCreateOwnedZoneAsync(await GetByItemSlotAsync(parentItemNodeId, slotName, ct), parentItemNodeId, slotName, ownerIsPage: false, ct);


    public async Task<List<OwnedZone>> GetOwnedZonesForPageAsync(Guid pageNodeId, CancellationToken ct = default)
        => await _tree.ZoneOwners()
            .Where(a => a.ParentPageNodeId == pageNodeId)
            .ToListAsync(ct);

    public async Task<List<OwnedZone>> GetOwnedZonesForItemsAsync(IReadOnlyCollection<Guid> itemNodeIds, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(itemNodeIds);
        if (itemNodeIds.Count == 0)
            return [];
        var owners = itemNodeIds.Select(id => (Guid?)id).ToList();
        return await _tree.ZoneOwners()
            .Where(a => owners.Contains(a.ParentItemNodeId))
            .ToListAsync(ct);
    }

    public async Task<List<ContentZoneDTO>> GetAllByPageAsync(Guid pageNodeId, CancellationToken ct = default)
    {
        var nodeIds = await _tree.ZoneOwners()
            .Where(a => a.ParentPageNodeId == pageNodeId)
            .Select(a => a.ZoneNodeId)
            .ToListAsync(ct);

        return await _context.Set<ContentZoneDTO>()
            .AsNoTracking()
            .AtReadContext(_readContext)
            .Where(z => nodeIds.Contains(z.Version.NodeId))
            .OrderBy(z => z.Name)
            .ToListAsync(ct);
    }

    public async Task<List<ContentZoneDTO>> GetAllByParentZoneAsync(Guid parentZoneNodeId, CancellationToken ct = default)
    {
        // A nested zone's parent zone is the zone its owning item currently sits in.
        var itemNodeIds = await _tree.CurrentDraftItems()
            .Where(ZoneRelations.InZone(parentZoneNodeId))
            .Select(i => i.Version.NodeId)
            .ToListAsync(ct);

        var nodeIds = await _tree.ZoneOwners()
            .Where(a => a.ParentItemNodeId != null && itemNodeIds.Contains(a.ParentItemNodeId.Value))
            .Select(a => a.ZoneNodeId)
            .ToListAsync(ct);

        return await _context.Set<ContentZoneDTO>()
            .AsNoTracking()
            .AtReadContext(_readContext)
            .Where(z => nodeIds.Contains(z.Version.NodeId))
            .OrderBy(z => z.Name)
            .ToListAsync(ct);
    }

    public async Task<HashSet<Guid>> GetZoneNodeIdsWithChildrenAsync(IEnumerable<Guid> zoneNodeIds, CancellationToken ct = default)
    {
        var ids = zoneNodeIds.ToList();
        if (ids.Count == 0)
            return [];

        var ownerItemIds = await _tree.ZoneOwners()
            .Where(a => a.ParentItemNodeId != null)
            .Select(a => a.ParentItemNodeId!.Value)
            .ToListAsync(ct);

        var parentIds = await _tree.CurrentDraftItems()
            .Where(ZoneRelations.InZones(ids))
            .Where(i => ownerItemIds.Contains(i.Version.NodeId))
            .Select(ZoneRelations.ZoneOf)
            .Distinct()
            .ToListAsync(ct);

        return [.. parentIds];
    }

    public async Task<List<string>> GetOwnedSlotsWithItemsAsync(Guid itemNodeId, CancellationToken ct = default)
    {
        var owned = await _tree.ZoneOwners()
            .Where(a => a.ParentItemNodeId == itemNodeId)
            .ToListAsync(ct);
        if (owned.Count == 0)
            return [];

        // Removed (inactive) widgets count: they move with their zone, so a restore finds them in the new view.
        var withItems = await _tree.CurrentDraftItems()
            .Where(ZoneRelations.InZones(owned.Select(a => a.ZoneNodeId)))
            .Select(ZoneRelations.ZoneOf)
            .Distinct()
            .ToListAsync(ct);

        return owned.Where(a => withItems.Contains(a.ZoneNodeId)).Select(a => a.SlotName).ToList();
    }

    public async Task<List<Guid>> GetDescendantItemNodeIdsAsync(Guid containerItemNodeId, CancellationToken ct = default)
    {
        // Any version counts, so a widget that once sat inside (since moved out or removed) keeps its rows in
        // the container's history.
        var result = new List<Guid>();
        var visited = new HashSet<Guid> { containerItemNodeId };
        var frontier = new List<Guid> { containerItemNodeId };

        while (frontier.Count > 0)
        {
            var owners = frontier;
            var zoneIds = await _tree.ZoneOwners()
                .Where(a => a.ParentItemNodeId != null && owners.Contains(a.ParentItemNodeId.Value))
                .Select(a => a.ZoneNodeId)
                .ToListAsync(ct);

            var itemIds = await _context.Set<ContentZoneItemDTO>()
                .AsNoTracking()
                .Where(ZoneRelations.InZones(zoneIds))
                .Where(i => !i.Version.Node.IsDeleted)
                .Select(i => i.Version.NodeId)
                .Distinct()
                .ToListAsync(ct);

            frontier = itemIds.Where(visited.Add).ToList();
            result.AddRange(frontier);
        }

        return result;
    }

    public async Task<Dictionary<Guid, ZoneOwnerSummary>> GetZoneOwnerSummariesAsync(
        IReadOnlyCollection<Guid> zoneNodeIds, CancellationToken ct = default)
    {
        if (zoneNodeIds.Count == 0)
            return [];

        var zoneIds = zoneNodeIds.Distinct().ToList();
        var owned = await _tree.ZoneOwners()
            .Where(a => zoneIds.Contains(a.ZoneNodeId))
            .ToListAsync(ct);
        if (owned.Count == 0)
            return [];

        var ownerIds = owned.Select(OwnerOf).Distinct().ToList();
        var owners = (await _context.Set<ContentVersion>()
                .AsNoTracking()
                .CurrentDrafts(Variant)
                .Where(v => ownerIds.Contains(v.NodeId))
                .Select(v => new { v.NodeId, v.Node.ContentTypeKey, v.Title })
                .ToListAsync(ct))
            .GroupBy(o => o.NodeId)
            .ToDictionary(g => g.Key, g => g.First());

        return owned
            .GroupBy(a => a.ZoneNodeId)
            .Select(g => g.First())
            .ToDictionary(a => a.ZoneNodeId, a =>
            {
                var ownerId = OwnerOf(a);
                var owner = owners.GetValueOrDefault(ownerId);
                return new ZoneOwnerSummary
                {
                    ZoneNodeId = a.ZoneNodeId,
                    SlotName = a.SlotName,
                    OwnerNodeId = ownerId,
                    OwnerContentTypeKey = owner?.ContentTypeKey,
                    OwnerTitle = owner?.Title,
                };
            });

        static Guid OwnerOf(OwnedZone a) => a.ParentPageNodeId ?? a.ParentItemNodeId!.Value;
    }

    public async Task<HashSet<Guid>> GetItemsWithUnpublishedChangesAsync(
        IReadOnlyCollection<Guid> itemNodeIds, CancellationToken ct = default)
    {
        if (itemNodeIds.Count == 0)
            return [];

        var ids = itemNodeIds.Distinct().ToList();
        var drafts = await _tree.OwnCurrentDraftItems()
            .Where(i => ids.Contains(i.Version.NodeId) && i.Version.State != ContentVersionState.Published)
            .ToListAsync(ct);
        if (drafts.Count == 0)
            return [];

        var draftIds = drafts.Select(i => i.Version.NodeId).ToList();
        var published = (await _context.Set<ContentZoneItemDTO>()
                .AsNoTracking()
                .InVariant(Variant)
                .Where(i => draftIds.Contains(i.Version.NodeId) && i.Version.State == ContentVersionState.Published)
                .ToListAsync(ct))
            .ToDictionary(i => i.Version.NodeId);

        return drafts
            .Where(d => published.TryGetValue(d.Version.NodeId, out var live) && !PageSetEquality.ItemsEqual(live, d))
            .Select(d => d.Version.NodeId)
            .ToHashSet();
    }

    public async Task<List<ItemOwnedZone>> GetItemOwnedZonesForPageAsync(Guid pageNodeId, CancellationToken ct = default)
    {
        // The zones of a widget the user may not view are as unknown to them as the widget.
        var owners = (await VisibleAsync(await _tree.GetDraftTreeItemsAsync(pageNodeId, ct), ct)).ToDictionary(i => i.Version.NodeId);
        if (owners.Count == 0)
            return [];

        var ownerIds = owners.Keys.ToList();
        var owned = await _tree.ZoneOwners()
            .Where(a => a.ParentItemNodeId != null && ownerIds.Contains(a.ParentItemNodeId.Value))
            .ToListAsync(ct);
        if (owned.Count == 0)
            return [];

        var activeZoneIds = await _tree.CurrentDraftItems()
            .Where(i => i.IsActive)
            .Where(ZoneRelations.InZones(owned.Select(a => a.ZoneNodeId)))
            .Select(ZoneRelations.ZoneOf)
            .Distinct()
            .ToListAsync(ct);

        return owned
            .Where(a => activeZoneIds.Contains(a.ZoneNodeId))
            .Select(a => new ItemOwnedZone(a.ZoneNodeId, a.SlotName, owners[a.ParentItemNodeId!.Value]))
            .ToList();
    }

    public async Task<Dictionary<Guid, int>> GetAssignmentCountsByNodeIdAsync(IEnumerable<Guid> nodeIds, CancellationToken ct = default)
    {
        var ids = nodeIds.ToList();
        if (ids.Count == 0) return [];

        // A zone has at most one owner; an ownerless (old global) zone has none.
        return (await _tree.ZoneOwners()
                .Where(a => ids.Contains(a.ZoneNodeId))
                .Select(a => a.ZoneNodeId)
                .ToListAsync(ct))
            .GroupBy(id => id)
            .ToDictionary(g => g.Key, g => g.Count());
    }

    public async Task<int> CountOwnerlessZonesAsync(CancellationToken ct = default)
    {
        var owned = _tree.ZoneOwners().Select(a => a.ZoneNodeId);
        return await _context.Set<ContentZoneDTO>()
            .AsNoTracking()
            .CurrentDrafts(ContentVariant.Default)
            .Where(z => !owned.Contains(z.Version.NodeId))
            .CountAsync(ct);
    }

    // ─── parent resolution ────────────────────────────────────────────────────

    public async Task<Guid?> GetParentPageNodeForZoneAsync(Guid zoneNodeId, CancellationToken ct = default)
        => (await _tree.WalkUpAsync(zoneNodeId, ct)).PageNodeId;

    // ─── lifecycle gate ───────────────────────────────────────────────────────

    /// <summary>An item action, with the page or page layout whose tree holds the item (when it is in one).</summary>
    private async Task<ContentOperation> ItemOperationAsync(ContentLifecycleAction action, Guid itemNodeId, CancellationToken ct)
    {
        var item = await EffectiveDraftAsync(itemNodeId, ct);
        var root = item == null ? null : await GetParentPageNodeForZoneAsync(item.ContentZoneNodeId, ct);
        return new ContentOperation(action, ItemTypeKey, itemNodeId, root);
    }

    /// <summary>An action on a page or page layout (the root of a zone tree), under its own content type.</summary>
    private async Task<ContentOperation> RootOperationAsync(ContentLifecycleAction action, Guid rootNodeId, CancellationToken ct)
    {
        var typeKey = await _context.Set<ContentNode>()
            .Where(n => n.Id == rootNodeId)
            .Select(n => n.ContentTypeKey)
            .FirstOrDefaultAsync(ct);
        return new ContentOperation(action, typeKey ?? string.Empty, rootNodeId);
    }

    // ─── page set changes ─────────────────────────────────────────────────────

    /// <summary>
    /// Reports the change to the page set of the root (page or page layout) whose tree holds the
    /// zone. Called once per write, after it committed.
    /// </summary>
    private async Task RecordAsync(Guid zoneNodeId, string note, CancellationToken ct)
    {
        foreach (var pageNodeId in await _tree.GetPagesForZoneAsync(zoneNodeId, ct))
        {
            // Before the history entry, so it holds the page's new draft.
            if (_draftOpener != null)
                await _draftOpener.OpenAsync(pageNodeId, note, ct);
            await _recorder.RecordDraftAsync(pageNodeId, note, ct);
        }
    }

    private async Task<string> ZoneNameAsync(Guid zoneNodeId, CancellationToken ct)
    {
        using var _ = UseDefaultZoneVariant();
        return (await _zoneStore.GetCurrentDraftAsync(zoneNodeId, ct))?.Name ?? "a zone";
    }

    /// <summary>What an update changed, e.g. "Content edited; Settings changed".</summary>
    private static string DescribeUpdate(ContentZoneItemDTO before, ContentZoneItemDTO after)
    {
        var changes = new List<string>();
        if (before.IsActive != after.IsActive)
            changes.Add(after.IsActive ? "Restored" : "Removed");
        if (before.ComponentName != after.ComponentName || before.ComponentPropertiesJson != after.ComponentPropertiesJson)
            changes.Add("Content edited");
        // UpdateItemAsync always gives the new version a metadata document; an old row may hold null.
        if ((before.MetadataJson ?? "{}") != after.MetadataJson)
            changes.Add("Settings changed");
        return changes.Count == 0 ? "Saved (no changes)" : string.Join("; ", changes);
    }

    // ─── item writes ──────────────────────────────────────────────────────────

    public Task<ContentZoneItemDTO?> GetItemByNodeIdAsync(Guid itemNodeId, CancellationToken ct = default)
        => EffectiveDraftAsync(itemNodeId, ct);

    /// <summary>
    /// An item's current draft as the current variant sees it: its own, else (an untranslated item in a non-default
    /// variant) the first of its fallbacks that has one (<see cref="ContentVariantFallback"/>: <c>fr</c>, then the
    /// default, for <c>fr-ca</c>). A write of the fallback copy goes through the store, which starts the item's version
    /// in the variant from the variant the copy was read in (<see cref="ContentStore{T}"/>), so a translation edits,
    /// moves or removes the widget it shows without touching the fallback's.
    /// </summary>
    private async Task<ContentZoneItemDTO?> EffectiveDraftAsync(Guid itemNodeId, CancellationToken ct)
    {
        var own = await _itemStore.GetCurrentDraftAsync(itemNodeId, ct);
        if (own != null || Variant == ContentVariant.Default)
            return own;

        foreach (var fallback in ContentVariantFallback.After(Variant, _context.SiteCultures))
        {
            using (_variantScope.Use(fallback))
            {
                if (await _itemStore.GetCurrentDraftAsync(itemNodeId, ct) is { } found)
                    return found;
            }
        }

        return null;
    }

    public async Task<ContentZoneItemDTO> AddItemAsync(Guid zoneNodeId, ContentZoneItemDTO item, CancellationToken ct = default)
    {
        if (item == null) throw new ArgumentNullException(nameof(item));

        return await _lifecycle.RunAsync(
            new ContentOperation(ContentLifecycleAction.Save, ItemTypeKey, null, await GetParentPageNodeForZoneAsync(zoneNodeId, ct),
                ComponentKey: item.ComponentName, ParentNodeId: zoneNodeId),
            c => AddItemCoreAsync(zoneNodeId, item, c),
            // The inner exception tells a caller that the gate refused, apart from the message.
            reason => throw new InvalidOperationException(reason, new ContentLifecycleDeniedException(reason)), ct);
    }

    private async Task<ContentZoneItemDTO> AddItemCoreAsync(Guid zoneNodeId, ContentZoneItemDTO item, CancellationToken ct)
    {

        ContentZoneDTO zone;
        using (UseDefaultZoneVariant())
            zone = await _zoneStore.GetCurrentDraftAsync(zoneNodeId, ct)
                ?? throw new InvalidOperationException($"Content zone with ID {zoneNodeId} not found.");

        // Widgets go live with their page or page layout; a zone with neither has nothing to publish them.
        if (!await IsPageOwnedZoneAsync(zoneNodeId, ct))
            throw new InvalidOperationException(IContentZoneService.OwnerlessZoneMessage);

        // New items always carry a metadata document, so the column never holds null on a write.
        if (string.IsNullOrWhiteSpace(item.MetadataJson))
            item.MetadataJson = "{}";

        // A caller may place the item at an ordinal in this zone; otherwise it goes last.
        var ordinal = item.ContentZoneNodeId == zoneNodeId ? item.Ordinal : 0;
        var mintOrdinal = ordinal == 0;

        using var _ = _changeSetScope.Begin(ChangeSetKind.Save, zoneNodeId, null);

        // Minting and saving share one transaction: the row lock in MintLastOrdinalAsync only helps
        // if the insert that consumes the minted ordinal commits while the lock is still held.
        var result = await RunAtomicallyAsync(async () =>
        {
            if (mintOrdinal)
                ZoneRelations.Place(item.Version, zoneNodeId, await MintLastOrdinalAsync(zoneNodeId, ct));

            using (_changeSetScope.UseChangeNote($"Added to {zone.Name}"))
            {
                var save = await _itemStore.SaveDraftAsync(item, null, ct);
                if (!save.Success)
                    return (false, save.ErrorMessage ?? "Failed to add content zone item.");
            }
            return (true, null);
        }, ct);
        if (!result.Success)
            throw new InvalidOperationException(result.ErrorMessage ?? "Failed to add content zone item.");

        await RecordAsync(zoneNodeId, $"Added {item.ComponentName} to {zone.Name}", ct);
        return item;
    }

    /// <summary>
    /// The zone's last ordinal + 1, minted under the zone's row lock (<see cref="LockZonesAsync"/>) so two
    /// concurrent adds cannot read the same MAX and share an ordinal, and an add cannot interleave with a
    /// reorder, move, restore or remap renumbering the same zone.
    /// </summary>
    private async Task<int> MintLastOrdinalAsync(Guid zoneNodeId, CancellationToken ct)
    {
        await LockZonesAsync([zoneNodeId], ct);

        // Every version in this variant or one it falls back to: an untranslated widget's fallback placement takes a
        // position in a translation's zone too.
        var variants = ContentVariantFallback.ChainFor(Variant, _context.SiteCultures).Entries
            .Select(v => v.Key)
            .ToList();
        var maxOrdinal = await _context.Set<ContentZoneItemDTO>()
            .Where(i => variants.Contains(i.Version.Culture + ":" + i.Version.Segment))
            .Where(ZoneRelations.InZone(zoneNodeId))
            .Select(ZoneRelations.ZoneOrdinal)
            .MaxAsync(o => (int?)o, ct) ?? 0;
        return maxOrdinal + 1;
    }

    /// <summary>
    /// Takes each zone's row lock for the rest of the enclosing transaction. Every write of a zone's
    /// ordinals (an add's mint, a reorder, a move, a restore, a remap) runs inside
    /// <see cref="RunAtomicallyAsync"/> and locks first, so they serialize per zone; there is no unique index
    /// on the ordinal, deliberately, because a reorder rewrites 1..n sequentially. The lock is the zone's own
    /// version rows, which exist even in an empty zone. Zones are locked in a fixed (id) order so two writers
    /// placing across the same pair of zones cannot deadlock. The InMemory provider (the unit-test database)
    /// has no row locks; a single-context test database cannot race itself anyway.
    /// </summary>
    private async Task LockZonesAsync(IEnumerable<Guid> zoneNodeIds, CancellationToken ct)
    {
        if (!_context.Database.IsRelational())
            return;

        // Interpolated, not ExecuteSqlRawAsync(sql, id, ct): that binds to the params overload and sends the
        // CancellationToken as a SQL parameter.
        foreach (var zoneNodeId in zoneNodeIds.Distinct().Order())
            await _context.Database.ExecuteSqlAsync(
                $"SELECT \"Id\" FROM \"ContentVersions\" WHERE \"NodeId\" = {zoneNodeId} FOR UPDATE", ct);
    }

    /// <summary>The version an update of <paramref name="existing"/> with <paramref name="item"/> saves.</summary>
    public static ContentZoneItemDTO MergeUpdate(ContentZoneItemDTO existing, ContentZoneItemDTO item) => existing with
    {
        ComponentName = item.ComponentName,
        ComponentPropertiesJson = item.ComponentPropertiesJson,
        // Null metadata means "not supplied": a content-config save must never wipe the
        // per-item metadata edited through the zone editor's metadata dialog. A blank supplied
        // document still normalizes to "{}" so the column never holds null on a write.
        MetadataJson = string.IsNullOrWhiteSpace(item.MetadataJson) ? existing.MetadataJson ?? "{}" : item.MetadataJson,
        IsActive = item.IsActive,
        // The caller's relation writes (e.g. config.* ids) ride on its own copy of the version; the
        // reloaded version would otherwise carry the old relations forward and drop them. Placement is
        // not an update's to change (that is a reorder or move), so a Zone write is dropped and the
        // existing zone and ordinal carry forward.
        Version = existing.Version with
        {
            RelationWrites = item.Version.RelationWrites
                .Where(w => w.Key != ZoneRelations.Zone)
                .ToDictionary(w => w.Key, w => w.Value)
        }
    };

    public Task<bool> UpdateItemAsync(ContentZoneItemDTO item, CancellationToken ct = default, int? expectedVersionNumber = null)
        => UpdateItemCoreAsync(item, expectedVersionNumber, null, ct);

    public Task<bool> UpdateItemAsync(ContentZoneItemDTO item, SlotRemapPlan remap, int? expectedVersionNumber, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(remap);
        return UpdateItemCoreAsync(item, expectedVersionNumber, remap, ct);
    }

    private async Task<bool> UpdateItemCoreAsync(ContentZoneItemDTO item, int? expectedVersionNumber, SlotRemapPlan? remap, CancellationToken ct)
    {
        if (item == null) throw new ArgumentNullException(nameof(item));

        var nodeId = item.Version.Node?.Id ?? Guid.Empty;
        if (nodeId == Guid.Empty)
            return false;

        // The widget it names: a container's view change (another widget) needs a create of that widget too.
        var operation = await ItemOperationAsync(ContentLifecycleAction.Save, nodeId, ct);
        return await _lifecycle.RunAsync(
            string.IsNullOrEmpty(item.ComponentName) ? operation : operation with { ComponentKey = item.ComponentName },
            c => UpdateItemGatedAsync(item, nodeId, expectedVersionNumber, remap, c),
            _ => false, ct);
    }

    private async Task<bool> UpdateItemGatedAsync(
        ContentZoneItemDTO item, Guid nodeId, int? expectedVersionNumber, SlotRemapPlan? remap, CancellationToken ct)
    {

        var existing = await EffectiveDraftAsync(nodeId, ct);
        if (existing == null)
            return false;

        var updated = MergeUpdate(existing, item);

        var note = DescribeUpdate(existing, updated);

        using var _ = _changeSetScope.Begin(ChangeSetKind.Save, nodeId, null);
        if (remap == null)
        {
            using (_changeSetScope.UseChangeNote(note))
            {
                var save = await _itemStore.SaveDraftAsync(updated, expectedVersionNumber, ct);
                if (!save.Success)
                    return false;
            }

            await RecordAsync(existing.ContentZoneNodeId, $"{updated.ComponentName}: {note}", ct);
            return true;
        }

        // A view change that may strand nested content: the container's save, the new view's zones and the
        // moves of its content into them commit together, as one history entry. The zones are created after
        // the version-checked save, so a stale or failed save leaves none behind.
        var moved = false;
        var result = await RunAtomicallyAsync(async () =>
        {
            ContentWriteResult save;
            using (_changeSetScope.UseChangeNote(note))
                save = await _itemStore.SaveDraftAsync(updated, expectedVersionNumber, ct);
            if (!save.Success)
                return (false, save.ErrorMessage);

            var moves = await PrepareMovesAsync(nodeId, remap, ct);
            moved = moves.Count > 0;
            return await ApplyMovesAsync(moves, ct);
        }, ct);
        if (!result.Success)
            return false;

        await RecordAsync(existing.ContentZoneNodeId, moved ? remap.HistoryNote : $"{updated.ComponentName}: {note}", ct);
        return true;
    }

    /// <summary>One target zone of a remap: its final order (existing items, then the moved ones) and which items moved.</summary>
    private sealed record SlotMoveGroup(string ToSlot, Guid ZoneNodeId, List<ContentZoneItemDTO> Order, HashSet<Guid> Moved);

    /// <summary>
    /// Resolves a remap plan against the container's zones: each target slot's zone (created if the new view
    /// never rendered it yet) and, appended after what it already holds, every current-draft item (active or
    /// removed, in order) of the source slots mapped onto it. A source slot with no zone, or one that is the
    /// target zone itself, is skipped.
    /// </summary>
    private async Task<List<SlotMoveGroup>> PrepareMovesAsync(Guid ownerItemNodeId, SlotRemapPlan plan, CancellationToken ct)
    {
        var groups = new List<SlotMoveGroup>();
        foreach (var move in plan.Moves)
        {
            var source = await GetByItemSlotAsync(ownerItemNodeId, move.FromSlot, ct);
            if (source == null)
                continue;

            var group = groups.FirstOrDefault(g => g.ToSlot == move.ToSlot);
            if (group == null)
            {
                var (_, owner) = await GetOrCreateByItemSlotAsync(ownerItemNodeId, move.ToSlot, ct);
                group = new SlotMoveGroup(move.ToSlot, owner.ZoneNodeId, await ZoneOrderAsync(owner.ZoneNodeId, ct), []);
                groups.Add(group);
            }

            if (source.ZoneNodeId == group.ZoneNodeId)
                continue;

            var items = await ZoneOrderAsync(source.ZoneNodeId, ct);
            group.Order.AddRange(items);
            group.Moved.UnionWith(items.Select(i => i.Version.NodeId));
        }

        return groups.Where(g => g.Moved.Count > 0).ToList();
    }

    private Task<List<ContentZoneItemDTO>> ZoneOrderAsync(Guid zoneNodeId, CancellationToken ct)
        => _tree.CurrentDraftItems()
            .Where(ZoneRelations.InZone(zoneNodeId))
            .OrderBy(ZoneRelations.ZoneOrdinal)
            .ToListAsync(ct);

    /// <summary>Writes each target zone's new order; moved items are noted as such, renumbered ones as siblings.</summary>
    private async Task<(bool Success, string? ErrorMessage)> ApplyMovesAsync(List<SlotMoveGroup> groups, CancellationToken ct)
    {
        await LockZonesAsync(groups.Select(g => g.ZoneNodeId), ct);
        foreach (var group in groups)
        {
            var notes = new OrderNotes(_ => SiblingNote,
                NoteFor: (item, _) => group.Moved.Contains(item.Version.NodeId) ? $"Moved to {group.ToSlot} (layout changed)" : SiblingNote);
            var result = await SaveZoneOrderAsync(group.ZoneNodeId, group.Order, notes, ct);
            if (!result.Success)
                return result;
        }

        return (true, null);
    }

    public async Task<bool> RemoveItemAsync(Guid itemNodeId, CancellationToken ct = default)
        => await _lifecycle.RunAsync(
            await ItemOperationAsync(ContentLifecycleAction.Save, itemNodeId, ct),
            c => RemoveItemCoreAsync(itemNodeId, c),
            _ => false, ct);

    private async Task<bool> RemoveItemCoreAsync(Guid itemNodeId, CancellationToken ct)
    {
        // Removal is never a delete: the item gets an inactive version, so its history stays and a restore
        // or a revert can bring it back. The item stays live until its page or page layout is published.
        var current = await EffectiveDraftAsync(itemNodeId, ct);
        if (current == null)
            return false;
        if (!current.IsActive)
            return true;

        using var _ = _changeSetScope.Begin(ChangeSetKind.Save, itemNodeId, null);
        using (_changeSetScope.UseChangeNote("Removed"))
        {
            // Expected = the version just read, so a concurrent edit between the read and this write fails
            // instead of being overwritten by the inactive copy.
            var save = await _itemStore.SaveDraftAsync(current with { IsActive = false }, current.Version.VersionNumber, ct);
            if (!save.Success)
                return false;
        }

        await RecordAsync(current.ContentZoneNodeId, $"Removed {current.ComponentName}", ct);
        return true;
    }

    public async Task<bool> ReorderItemsAsync(Guid zoneNodeId, List<Guid> itemNodeIdsInOrder, CancellationToken ct = default)
        => await _lifecycle.RunAsync(
            new ContentOperation(ContentLifecycleAction.Reorder, ItemTypeKey, zoneNodeId, await GetParentPageNodeForZoneAsync(zoneNodeId, ct)),
            c => ReorderItemsCoreAsync(zoneNodeId, itemNodeIdsInOrder, c),
            _ => false, ct);

    private async Task<bool> ReorderItemsCoreAsync(Guid zoneNodeId, List<Guid> itemNodeIdsInOrder, CancellationToken ct)
    {
        // Resolve and validate every id up front so a bad id never causes a partial reorder. A reorder
        // that writes some ordinals and then reports failure is worse than a rejected one.
        var resolved = new List<ContentZoneItemDTO>(itemNodeIdsInOrder.Count);
        foreach (var itemNodeId in itemNodeIdsInOrder)
        {
            var current = await EffectiveDraftAsync(itemNodeId, ct);
            if (current == null || current.ContentZoneNodeId != zoneNodeId)
                return false;

            resolved.Add(current);
        }

        // The editor sends only what it shows (the active items). Everything else in the zone — removed items
        // above all — keeps its place, and the requested items fill the positions they held in the new order,
        // so the whole zone is renumbered and a removed item never shares an ordinal with a live one if its
        // removal is later undone.
        var requested = resolved.Select(i => i.Version.NodeId).ToHashSet();
        var queue = new Queue<ContentZoneItemDTO>(resolved);
        var order = (await ZoneOrderAsync(zoneNodeId, ct))
            .Select(i => requested.Contains(i.Version.NodeId) ? queue.Dequeue() : i)
            .ToList();
        // Only a repeated id is left over; its second save is stale, so such a request fails as a whole.
        order.AddRange(queue);

        using var _ = _changeSetScope.Begin(ChangeSetKind.Save, zoneNodeId, null);

        // Each save is version-checked, so a concurrent edit can still fail the loop partway: the
        // transaction keeps that from leaving half-rewritten (duplicate) ordinals behind. Only items whose
        // position changes get a new version.
        var result = await RunAtomicallyAsync(
            () => SaveZoneOrderAsync(zoneNodeId, order, ReorderNotes, ct), ct);
        if (!result.Success)
            return false;

        await RecordAsync(zoneNodeId, $"Reordered {await ZoneNameAsync(zoneNodeId, ct)}", ct);
        return true;
    }

    public async Task<(bool Success, string? ErrorMessage)> MoveItemAsync(
        Guid itemNodeId, Guid targetZoneNodeId, int position, CancellationToken ct = default, int? expectedVersionNumber = null)
    {
        var hidden = await HiddenItemsAsync(targetZoneNodeId, ct);
        var operation = await ItemOperationAsync(ContentLifecycleAction.Move, itemNodeId, ct);
        // Into another zone: that zone's rules say who may add widgets there.
        if (await EffectiveDraftAsync(itemNodeId, ct) is { } moving && moving.ContentZoneNodeId != targetZoneNodeId)
            operation = operation with { ParentNodeId = targetZoneNodeId };
        return await _lifecycle.RunAsync(
            operation,
            c => MoveItemCoreAsync(itemNodeId, targetZoneNodeId, position, hidden, expectedVersionNumber, c),
            reason => (false, (string?)reason), ct);
    }

    private async Task<(bool Success, string? ErrorMessage)> MoveItemCoreAsync(
        Guid itemNodeId, Guid targetZoneNodeId, int position, IReadOnlySet<Guid> hidden, int? expectedVersionNumber,
        CancellationToken ct)
    {
        var item = await EffectiveDraftAsync(itemNodeId, ct);
        if (item == null || !item.IsActive)
            return (false, IContentZoneService.ItemNotFoundMessage);

        // The caller's view of the widget: reject the move when it was edited since the page loaded,
        // so a drop can never silently overwrite a concurrent edit.
        if (expectedVersionNumber.HasValue && item.Version.VersionNumber != expectedVersionNumber.Value)
            return (false, ContentStore<ContentZoneItemDTO>.StaleVersionMessage);
        // A move to where the widget already is saves nothing.
        SavedVersionScope.Report(itemNodeId, new ContentVariant(item.Version.Culture, item.Version.Segment), item.Version.VersionNumber);

        using (UseDefaultZoneVariant())
        if (await _zoneStore.GetCurrentDraftAsync(targetZoneNodeId, ct) == null)
            return (false, "Target zone not found.");

        var sourceZoneNodeId = item.ContentZoneNodeId;
        var (targetPageNodeId, targetOwners) = await _tree.WalkUpAsync(targetZoneNodeId, ct);
        if (sourceZoneNodeId != targetZoneNodeId)
        {
            // Moving between zones is only meaningful inside one root's draft: another page or layout
            // publishes on its own schedule, so it can't hold this one's pending move.
            var sourcePageNodeId = await GetParentPageNodeForZoneAsync(sourceZoneNodeId, ct);
            if (!targetPageNodeId.HasValue || sourcePageNodeId != targetPageNodeId)
                return (false, "Widgets can only be moved between zones of the same page.");

            // A container can't go into one of its own nested zones (at any depth).
            if (targetOwners.Contains(itemNodeId))
                return (false, "A widget cannot be moved into itself.");
        }

        // The target's items with the moved one inserted. Removed (inactive) items are renumbered too, in
        // place, so they never share an ordinal with a live item if their removal is later discarded.
        // The position counts only the active items the user may view, since that is the order the editor shows.
        var siblings = (await ZoneOrderAsync(targetZoneNodeId, ct))
            .Where(i => i.Version.NodeId != itemNodeId)
            .ToList();
        var active = siblings.Where(i => i.IsActive && !hidden.Contains(i.Version.NodeId)).ToList();
        var activeIndex = Math.Clamp(position, 0, active.Count);
        var insertAt = activeIndex < active.Count
            ? siblings.FindIndex(i => i.VersionId == active[activeIndex].VersionId)
            : siblings.Count;
        // Inserted with its stored zone, so a cross-zone move is never skipped as "unchanged".
        siblings.Insert(insertAt, item);

        var targetName = await ZoneNameAsync(targetZoneNodeId, ct);
        var crossZone = sourceZoneNodeId != targetZoneNodeId;
        var notes = new OrderNotes(_ => SiblingNote, itemNodeId,
            p => crossZone ? $"Moved to {targetName} (position {p})" : $"Moved to position {p}");

        using var _ = _changeSetScope.Begin(ChangeSetKind.Save, targetZoneNodeId, null);

        // Both zones' renumbering commits together or not at all, so a stale sibling in the source
        // zone can never leave the widget moved while the API reports the move as failed.
        var result = await RunAtomicallyAsync(
            () => SavePlacementAsync(targetZoneNodeId, sourceZoneNodeId, siblings, notes, ct), ct);
        if (result.Success)
            await RecordAsync(targetZoneNodeId, crossZone
                ? $"Moved {item.ComponentName} to {targetName}"
                : $"Moved {item.ComponentName} within {targetName}", ct);
        return result;
    }

    public Task<(bool Success, string? ErrorMessage)> RestoreItemVersionAsync(
        Guid versionId, string? metadataJson, int? expectedVersionNumber, CancellationToken ct = default)
        => RestoreItemVersionCoreAsync(versionId, metadataJson, expectedVersionNumber, null, ct);

    public Task<(bool Success, string? ErrorMessage)> RestoreItemVersionAsync(
        Guid versionId, string? metadataJson, int? expectedVersionNumber, SlotRemapPlan remap, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(remap);
        return RestoreItemVersionCoreAsync(versionId, metadataJson, expectedVersionNumber, remap, ct);
    }

    private async Task<(bool Success, string? ErrorMessage)> RestoreItemVersionCoreAsync(
        Guid versionId, string? metadataJson, int? expectedVersionNumber, SlotRemapPlan? remap, CancellationToken ct)
    {
        var nodeId = (await _itemStore.GetVersionAsync(versionId, ct))?.Version.NodeId;
        var operation = nodeId is { } id
            ? await ItemOperationAsync(ContentLifecycleAction.Restore, id, ct)
            : new ContentOperation(ContentLifecycleAction.Restore, ItemTypeKey);
        return await _lifecycle.RunAsync(
            operation,
            c => RestoreItemVersionGatedAsync(versionId, metadataJson, expectedVersionNumber, remap, c),
            reason => (false, (string?)reason), ct);
    }

    private async Task<(bool Success, string? ErrorMessage)> RestoreItemVersionGatedAsync(
        Guid versionId, string? metadataJson, int? expectedVersionNumber, SlotRemapPlan? remap, CancellationToken ct)
    {
        var historical = await _itemStore.GetVersionAsync(versionId, ct);
        if (historical == null)
            return (false, IContentZoneService.VersionNotFoundMessage);

        // The restore runs in the restored version's own variant (the store's rule): the stale check compares
        // against, and the write edits, that language's draft — whatever the caller's selected culture was
        // (MCP without a culture, a stale tab). In the zone editor the shown draft is that variant's, so the
        // behavior is unchanged there.
        using var restoredVariantScope = _variantScope.Use(
            new ContentVariant(historical.Version.Culture, historical.Version.Segment));

        var itemNodeId = historical.Version.NodeId;
        var current = await EffectiveDraftAsync(itemNodeId, ct);
        if (current == null)
            return (false, IContentZoneService.ItemNotFoundMessage);

        if (expectedVersionNumber.HasValue && current.Version.VersionNumber != expectedVersionNumber.Value)
            return (false, ContentStore<ContentZoneItemDTO>.StaleVersionMessage);

        // The version goes back where it was. That zone must still exist and, for a page's widget, still
        // be in the same page's (or layout's) tree, and not inside the widget itself.
        var targetZoneNodeId = historical.ContentZoneNodeId;
        var sourceZoneNodeId = current.ContentZoneNodeId;
        using (UseDefaultZoneVariant())
        if (await _zoneStore.GetCurrentDraftAsync(targetZoneNodeId, ct) == null)
            return (false, IContentZoneService.RestoreZoneMissingMessage);

        var (targetPageNodeId, targetOwners) = await _tree.WalkUpAsync(targetZoneNodeId, ct);
        if (targetZoneNodeId != sourceZoneNodeId
            && (!targetPageNodeId.HasValue
                || targetPageNodeId != await GetParentPageNodeForZoneAsync(sourceZoneNodeId, ct)
                || targetOwners.Contains(itemNodeId)))
            return (false, IContentZoneService.RestoreZoneMissingMessage);

        // The restored content keeps the item's current zone here, so the placement save below always
        // writes it — content and position land in a single new version.
        var restored = current with
        {
            ComponentName = historical.ComponentName,
            ComponentPropertiesJson = historical.ComponentPropertiesJson,
            MetadataJson = metadataJson ?? historical.MetadataJson ?? "{}",
            IsActive = historical.IsActive
        };
        var siblings = (await ZoneOrderAsync(targetZoneNodeId, ct))
            .Where(i => i.Version.NodeId != itemNodeId)
            .ToList();
        var insertAt = siblings.FindIndex(i => i.Ordinal >= historical.Ordinal);
        siblings.Insert(insertAt < 0 ? siblings.Count : insertAt, restored);

        var versionNumber = historical.Version.VersionNumber;
        var notes = new OrderNotes(_ => SiblingNote, itemNodeId, _ => $"Restored from version {versionNumber}", AlwaysSavePrimary: true,
            FailureMessage: "Failed to restore the widget.");

        using var _ = _changeSetScope.Begin(ChangeSetKind.Restore, itemNodeId, null);

        // The content, the placement and the renumbering of both zones commit together — with the restored
        // view's zones and the moves of a restored container's content into them (created only once the
        // placement saved).
        var moved = false;
        var result = await RunAtomicallyAsync(async () =>
        {
            var placed = await SavePlacementAsync(targetZoneNodeId, sourceZoneNodeId, siblings, notes, ct);
            if (!placed.Success || remap == null)
                return placed;

            var moves = await PrepareMovesAsync(itemNodeId, remap, ct);
            moved = moves.Count > 0;
            return await ApplyMovesAsync(moves, ct);
        }, ct);
        if (result.Success)
        {
            var note = $"Restored {historical.ComponentName} from version {versionNumber}";
            await RecordAsync(targetZoneNodeId, moved ? $"{note}; {remap!.HistoryNote}" : note, ct);
        }
        return result;
    }

    /// <summary>
    /// The change notes a zone-order save stamps: the primary item's (the one moved or restored, if any)
    /// and everyone else's, each given the item's new 1-based position.
    /// </summary>
    private sealed record OrderNotes(
        Func<int, string> Others, Guid? PrimaryNodeId = null, Func<int, string>? Primary = null, bool AlwaysSavePrimary = false,
        string FailureMessage = "Failed to move the widget.", Func<ContentZoneItemDTO, int, string>? NoteFor = null)
    {
        /// <summary>The note for a non-primary item: <see cref="NoteFor"/> when given (per item), else <see cref="Others"/>.</summary>
        public string ForOther(ContentZoneItemDTO item, int position) => NoteFor?.Invoke(item, position) ?? Others(position);
    }

    private static readonly OrderNotes ReorderNotes = new(p => $"Reordered (position {p})");
    private static readonly OrderNotes SiblingNotes = new(_ => SiblingNote);

    /// <summary>
    /// Writes <paramref name="targetOrder"/> as the target zone's order, then (for a cross-zone placement)
    /// renumbers what stayed behind in the source zone. Runs inside the caller's
    /// <see cref="RunAtomicallyAsync"/> so both zones are written together or not at all.
    /// </summary>
    private async Task<(bool Success, string? ErrorMessage)> SavePlacementAsync(
        Guid targetZoneNodeId, Guid sourceZoneNodeId, List<ContentZoneItemDTO> targetOrder,
        OrderNotes notes, CancellationToken ct)
    {
        // Both zones up front, in lock order, before either is written.
        await LockZonesAsync([targetZoneNodeId, sourceZoneNodeId], ct);

        var target = await SaveZoneOrderAsync(targetZoneNodeId, targetOrder, notes, ct);
        if (!target.Success)
            return target;

        // A cross-zone placement leaves an ordinal gap in the source zone: renumber what remains. The
        // placed item's draft already sits in the target zone, so the query finds only what stayed
        // behind. Both zones belong to the same root (validated by the callers).
        if (sourceZoneNodeId == targetZoneNodeId)
            return target;

        var remaining = await ZoneOrderAsync(sourceZoneNodeId, ct);
        return await SaveZoneOrderAsync(sourceZoneNodeId, remaining, SiblingNotes, ct);
    }

    /// <summary>
    /// Runs a multi-save write in one DB transaction (<see cref="CmsTransaction"/>), committing only when it
    /// succeeds. On failure the rollback restores the rows and clears the change tracker: the earlier saves left
    /// it holding values the database no longer has, which the scoped context would otherwise serve back
    /// (identity resolution) or replay on its next SaveChanges.
    /// </summary>
    private Task<(bool Success, string? ErrorMessage)> RunAtomicallyAsync(
        Func<Task<(bool Success, string? ErrorMessage)>> write, CancellationToken ct)
        => _transaction.RunWithResultAsync(_ => write(), ct);

    /// <summary>
    /// Writes ordinals 1..n for <paramref name="itemsInOrder"/>, all placed in <paramref name="zoneNodeId"/>
    /// (which is how a moved item changes zone). An item already in the zone at its ordinal is left alone,
    /// so a move mints no needless versions of its siblings — except the primary item when
    /// <see cref="OrderNotes.AlwaysSavePrimary"/> (a restore, whose content changed). Each version is noted
    /// per <paramref name="notes"/>. Every save carries the version the item was read with, so a concurrent
    /// edit to a sibling fails the whole reorder instead of being overwritten by a stale copy (reported with
    /// the store's "changed by someone else" message). The zone is locked first (<see cref="LockZonesAsync"/>)
    /// and re-read: a planned item changed since the caller read it fails the write as stale, and an item an
    /// add committed meanwhile goes last, so no two items ever share an ordinal. Earlier saves are not undone
    /// here: the caller owns the change-set scope and runs this inside <see cref="RunAtomicallyAsync"/>.
    /// </summary>
    private async Task<(bool Success, string? ErrorMessage)> SaveZoneOrderAsync(
        Guid zoneNodeId, List<ContentZoneItemDTO> itemsInOrder, OrderNotes notes, CancellationToken ct)
    {
        await LockZonesAsync([zoneNodeId], ct);

        // The order was planned from a read taken before the lock. Under it, the zone as it is now decides:
        // a planned item still here at another version than it was read with (a concurrent move, reorder
        // or edit) fails the write as stale — the skip below would otherwise trust its stale ordinal and
        // never version-check it — while an item an add committed meanwhile goes last. A planned item that
        // left the zone meanwhile cannot collide: its stale copy is either skipped (a gap) or saved and
        // refused by the store's version check.
        var now = await ZoneOrderAsync(zoneNodeId, ct);
        var nowById = now.ToDictionary(i => i.Version.NodeId);
        if (itemsInOrder.Any(i => nowById.TryGetValue(i.Version.NodeId, out var current)
                && current.Version.VersionNumber != i.Version.VersionNumber))
            return (false, ContentStore<ContentZoneItemDTO>.StaleVersionMessage);

        var planned = itemsInOrder.Select(i => i.Version.NodeId).ToHashSet();
        var joined = now.Where(i => !planned.Contains(i.Version.NodeId)).ToList();
        if (joined.Count > 0)
            itemsInOrder = [.. itemsInOrder, .. joined];

        for (int i = 0; i < itemsInOrder.Count; i++)
        {
            var current = itemsInOrder[i];
            var position = i + 1;
            var isPrimary = current.Version.NodeId == notes.PrimaryNodeId;
            if (!(isPrimary && notes.AlwaysSavePrimary) && current.ContentZoneNodeId == zoneNodeId && current.Ordinal == position)
                continue;

            ContentWriteResult save;
            using (_changeSetScope.UseChangeNote(isPrimary ? notes.Primary!(position) : notes.ForOther(current, position)))
            {
                save = await _itemStore.SaveDraftAsync(
                    ZoneRelations.Placed(current, zoneNodeId, position),
                    current.Version.VersionNumber, ct);
            }

            if (!save.Success)
                return (false, save.ErrorMessage == ContentStore<ContentZoneItemDTO>.StaleVersionMessage
                    ? save.ErrorMessage
                    : notes.FailureMessage);
        }

        return (true, null);
    }

    // ─── page draft lifecycle ─────────────────────────────────────────────────

    public Task<List<Guid>> GetZoneTreeNodeIdsForPageAsync(Guid pageNodeId, CancellationToken ct = default)
        => _tree.GetZoneTreeNodeIdsAsync(pageNodeId, ct);

    public async Task<List<Guid>> GetPendingItemNodeIdsAsync(IEnumerable<Guid> zoneNodeIds, CancellationToken ct = default)
    {
        var ids = zoneNodeIds.ToList();
        if (ids.Count == 0)
            return [];

        return await PendingItems()
            .Where(ZoneRelations.InZones(ids))
            .Select(i => i.Version.NodeId)
            .Distinct()
            .ToListAsync(ct);
    }

    public async Task<PageTreeLiveItems> GetLiveTreeItemsForPageAsync(Guid pageNodeId, CancellationToken ct = default)
    {
        // What the page shows live: the zone tree's own walk (active items under active containers).
        var live = await _tree.GetLiveTreeItemsAsync(pageNodeId, ct);

        // Every other published item in the tree is not shown, so its route rows are stale: a removed
        // (inactive) widget, and an active one nested, at any depth, under a removed container (the walk
        // stops there). Zone scope is the whole tree, since a removed container keeps its nested zones.
        var zoneIds = await GetZoneTreeNodeIdsForPageAsync(pageNodeId, ct);
        var liveIds = live.Select(i => i.Version.NodeId).ToList();
        var chain = ContentVariantFallback.ChainFor(Variant, _context.SiteCultures);
        var removed = zoneIds.Count == 0
            ? []
            : await _context.Set<ContentZoneItemDTO>()
                .AsNoTracking()
                .PublishedIn(chain)
                .Where(i => !liveIds.Contains(i.Version.NodeId))
                .Where(ZoneRelations.InZones(zoneIds))
                .ToListAsync(ct);

        return new PageTreeLiveItems(live, removed);
    }

    public Task<HashSet<Guid>> GetPagesWithPendingZoneChangesAsync(IEnumerable<Guid> pageNodeIds, CancellationToken ct = default)
        => _tree.GetPagesWithPendingZoneChangesAsync(pageNodeIds, ct);

    public async Task<PageZonePublishResult> PublishPageZonesAsync(Guid pageNodeId, CancellationToken ct = default)
        => await _lifecycle.RunAsync(
            await RootOperationAsync(ContentLifecycleAction.Publish, pageNodeId, ct),
            async c => await PublishItemsAsync(
                pageNodeId, await GetPendingItemNodeIdsAsync(await GetZoneTreeNodeIdsForPageAsync(pageNodeId, c), c), c),
            DeniedPublish, ct);

    public async Task<PageZonePublishResult> PublishPageZoneItemsAsync(Guid pageNodeId, IReadOnlyCollection<Guid> itemNodeIds, CancellationToken ct = default)
        => await _lifecycle.RunAsync(
            await RootOperationAsync(ContentLifecycleAction.Publish, pageNodeId, ct),
            async c =>
            {
                var pendingIds = await GetPendingItemNodeIdsAsync(await GetZoneTreeNodeIdsForPageAsync(pageNodeId, c), c);
                return await PublishItemsAsync(pageNodeId, pendingIds.Where(itemNodeIds.Contains).ToList(), c);
            },
            DeniedPublish, ct);

    private static PageZonePublishResult DeniedPublish(string reason) => new([], [reason]);

    public async Task<List<Guid>> UnpublishRootZoneVariantAsync(Guid rootNodeId, CancellationToken ct = default)
    {
        if (Variant == ContentVariant.Default)
            return [];

        return await _lifecycle.RunAsync(
            await RootOperationAsync(ContentLifecycleAction.Unpublish, rootNodeId, ct),
            c => UnpublishRootZoneVariantCoreAsync(rootNodeId, c),
            _ => new List<Guid>(), ct);
    }

    private async Task<List<Guid>> UnpublishRootZoneVariantCoreAsync(Guid rootNodeId, CancellationToken ct)
    {
        var zoneIds = await GetZoneTreeNodeIdsForPageAsync(rootNodeId, ct);
        if (zoneIds.Count == 0)
            return [];

        // The variant's own live items (removed ones too: an inactive published version is live as "not shown").
        var live = await _context.Set<ContentZoneItemDTO>()
            .AsNoTracking()
            .InVariant(Variant)
            .Where(i => i.Version.State == ContentVersionState.Published && !i.Version.Node.IsDeleted)
            .Where(ZoneRelations.InZones(zoneIds))
            .Select(i => i.Version.NodeId)
            .Distinct()
            .ToListAsync(ct);

        var unpublished = new List<Guid>();
        foreach (var itemNodeId in live)
        {
            var result = await _itemStore.UnpublishAsync(itemNodeId, ct);
            if (result.Success)
                unpublished.Add(itemNodeId);
            else
                _logger.Warning("Unpublishing zone item {ItemNodeId} ({Culture}/{Segment}) with its root {RootNodeId} failed: {Error}",
                    itemNodeId, Variant.Culture, Variant.Segment, rootNodeId, result.ErrorMessage);
        }

        return unpublished;
    }

    /// <summary>Publishes the items of <paramref name="rootNodeId"/>'s zones, each checked on its own.</summary>
    private async Task<PageZonePublishResult> PublishItemsAsync(Guid rootNodeId, List<Guid> itemNodeIds, CancellationToken ct)
    {
        var published = new List<ContentZoneItemDTO>();
        var errors = new List<string>();
        var failed = new List<Guid>();
        foreach (var itemNodeId in itemNodeIds)
        {
            if (await _lifecycle.CheckItemAsync(new ContentOperation(ContentLifecycleAction.Publish, ItemTypeKey, itemNodeId, rootNodeId), ct) is { } refused)
            {
                errors.Add(refused);
                failed.Add(itemNodeId);
                continue;
            }

            var result = await _itemStore.PublishAsync(itemNodeId, ct);
            var item = result.Success ? await _itemStore.GetCurrentDraftAsync(itemNodeId, ct) : null;
            if (item == null)
            {
                errors.Add(result.ErrorMessage ?? $"Content zone item {itemNodeId} could not be published.");
                failed.Add(itemNodeId);
                continue;
            }

            published.Add(item);
        }

        return new PageZonePublishResult(published, errors) { FailedItemNodeIds = failed };
    }

    // ─── helpers ──────────────────────────────────────────────────────────────

    private async Task<bool> IsPageOwnedZoneAsync(Guid zoneNodeId, CancellationToken ct)
        => (await GetParentPageNodeForZoneAsync(zoneNodeId, ct)).HasValue;

    /// <summary>Items whose current draft differs from what is live (never published, or edited since).</summary>
    private IQueryable<ContentZoneItemDTO> PendingItems()
        => _context.Set<ContentZoneItemDTO>()
            .AsNoTracking()
            .CurrentDrafts(Variant)
            .Where(i => i.Version.State != ContentVersionState.Published);

    /// <summary>
    /// The owner's zone in <paramref name="slotName"/>: the existing one when <paramref name="owned"/> resolves,
    /// else created (published at once) on its deterministic node id. A concurrent create of the same zone
    /// loses on the node's primary key and reads the winner's zone instead. A caller's open transaction (a
    /// container's view-change save) is joined as-is, so its rollback undoes the zone too.
    /// </summary>
    private async Task<(ContentZoneDTO Zone, OwnedZone Owner)> GetOrCreateOwnedZoneAsync(
        OwnedZone? owned, Guid ownerNodeId, string slotName, bool ownerIsPage, CancellationToken ct)
    {
        var zoneNodeId = owned?.ZoneNodeId ?? ZoneNodeIds.For(ownerNodeId, slotName);
        owned ??= new OwnedZone
        {
            ZoneNodeId = zoneNodeId,
            SlotName = slotName,
            ParentPageNodeId = ownerIsPage ? ownerNodeId : null,
            ParentItemNodeId = ownerIsPage ? null : ownerNodeId
        };

        var existing = await ResolveZoneAsync(zoneNodeId, ct);
        if (existing != null)
            return (existing, owned);

        var zone = NewZone(slotName);
        ZoneRelations.Own(zone.Version, ownerNodeId, slotName);
        // A zone is created by what renders it (often a GET of the zone editor), so it is the system's write.
        return await _lifecycle.RunAsSystemAsync(
            new ContentOperation(ContentLifecycleAction.Save, ZoneTypeKey, zoneNodeId, ownerIsPage ? ownerNodeId : null),
            c => CreateOwnedZoneAsync(zone, zoneNodeId, owned, c),
            reason => throw new InvalidOperationException(reason), ct);
    }

    /// <summary>Creates and publishes a new owned zone on its deterministic node id (or reads a concurrent winner's).</summary>
    private async Task<(ContentZoneDTO Zone, OwnedZone Owner)> CreateOwnedZoneAsync(
        ContentZoneDTO zone, Guid zoneNodeId, OwnedZone owned, CancellationToken ct)
    {
        using var _ = UseDefaultZoneVariant();
        var save = await _zoneStore.CreateWithNodeIdAsync(zone, zoneNodeId, ct);
        if (!save.Success)
        {
            if (save.ErrorMessage == ContentStore<ContentZoneDTO>.AlreadyExistsMessage
                && await ResolveZoneAsync(zoneNodeId, ct) is { } raced)
                return (raced, owned);
            throw new InvalidOperationException(save.ErrorMessage ?? "Failed to create content zone.");
        }

        var published = await _zoneStore.PublishAsync(zoneNodeId, ct);
        if (!published.Success)
            throw new InvalidOperationException(published.ErrorMessage ?? "Failed to publish content zone.");
        return (zone, owned);
    }

    public async Task<bool> DeleteZoneAsync(Guid zoneNodeId, CancellationToken ct = default)
        => await _lifecycle.RunAsync(
            new ContentOperation(ContentLifecycleAction.Delete, ZoneTypeKey, zoneNodeId, await GetParentPageNodeForZoneAsync(zoneNodeId, ct)),
            c => DeleteZoneCoreAsync(zoneNodeId, [], c),
            _ => false, ct);

    /// <summary>
    /// Deletes one zone with its content. The zone's ownership is a relation on its own versions, so it
    /// goes with them — and stays until then, so <paramref name="visited"/> stops a nested-zone cycle from
    /// leading back here.
    /// </summary>
    private async Task<bool> DeleteZoneCoreAsync(Guid zoneNodeId, HashSet<Guid> visited, CancellationToken ct)
    {
        if (!visited.Add(zoneNodeId))
            return true;

        foreach (var itemNodeId in await ItemNodeIdsInZoneAsync(zoneNodeId, ct))
        {
            // A widget whose published version lives in another zone was dragged in (or has since been
            // published elsewhere): it goes home instead of being deleted.
            switch (await ReturnHomeAsync(itemNodeId, zoneNodeId, ct))
            {
                case false:
                    return false;
                case true:
                    continue;
            }

            await DeleteItemCoreAsync(itemNodeId, visited, ct);
        }

        using var _ = UseDefaultZoneVariant();
        return await _zoneStore.DeleteAsync(zoneNodeId, softDelete: false, ct);
    }

    public async Task<bool> DeleteItemAsync(Guid itemNodeId, CancellationToken ct = default)
        => await _lifecycle.RunAsync(
            await ItemOperationAsync(ContentLifecycleAction.Delete, itemNodeId, ct),
            c => DeleteItemCoreAsync(itemNodeId, [], c),
            _ => false, ct);

    private async Task<bool> DeleteItemCoreAsync(Guid itemNodeId, HashSet<Guid> visited, CancellationToken ct)
    {
        await DeleteItemOwnedZonesAsync(itemNodeId, visited, ct);

        // A routable widget item owns CMSRouteDTO rows keyed to its node id; sweep them before the
        // item is hard-deleted so the route table never dangles at a deleted node.
        await _routeService.DeleteByOwningContentAsync(itemNodeId, ct);
        return await _itemStore.DeleteAsync(itemNodeId, softDelete: false, ct);
    }

    public async Task DeletePageZonesAsync(Guid pageNodeId, CancellationToken ct = default)
        => await _lifecycle.RunAsync(
            await RootOperationAsync(ContentLifecycleAction.Delete, pageNodeId, ct),
            async c =>
            {
                var visited = new HashSet<Guid>();
                foreach (var owned in await GetOwnedZonesForPageAsync(pageNodeId, c))
                    await DeleteZoneCoreAsync(owned.ZoneNodeId, visited, c);
                return true;
            },
            reason => throw new InvalidOperationException(reason), ct);

    /// <summary>
    /// Deletes the zones nested in an item (a container widget's slots) and, through them, their own
    /// items and nested zones.
    /// </summary>
    private async Task DeleteItemOwnedZonesAsync(Guid itemNodeId, HashSet<Guid> visited, CancellationToken ct)
    {
        var owned = await _tree.ZoneOwners()
            .Where(a => a.ParentItemNodeId == itemNodeId)
            .Select(a => a.ZoneNodeId)
            .ToListAsync(ct);
        foreach (var childId in owned)
            await DeleteZoneCoreAsync(childId, visited, ct);
    }

    /// <summary>The item's published version id when that version sits outside <paramref name="zoneNodeId"/>.</summary>
    // The system's: it is a step of a delete the gate has already allowed, and a zone follows its page's rights.
    public async Task<bool> ReturnStrayItemsAsync(Guid zoneNodeId, CancellationToken ct = default)
        => await _lifecycle.RunAsSystemAsync(
            new ContentOperation(ContentLifecycleAction.Delete, ZoneTypeKey, zoneNodeId, await GetParentPageNodeForZoneAsync(zoneNodeId, ct)),
            async c =>
            {
                foreach (var itemNodeId in await ItemNodeIdsInZoneAsync(zoneNodeId, c))
                {
                    if (await ReturnHomeAsync(itemNodeId, zoneNodeId, c) == false)
                        return false;
                }
                return true;
            },
            _ => false, ct);

    /// <summary>
    /// Sends an item whose published version lives in another zone back there, and drops its versions in
    /// <paramref name="zoneNodeId"/>: sending it home is a new version copying the published one, so the versions left
    /// here are all older and can go. Null when the item is at home here; else whether it went.
    /// </summary>
    private async Task<bool?> ReturnHomeAsync(Guid itemNodeId, Guid zoneNodeId, CancellationToken ct)
    {
        var publishedOutside = await PublishedVersionOutsideAsync(itemNodeId, zoneNodeId, ct);
        if (!publishedOutside.HasValue)
            return null;
        // An item in the recycle bin keeps its versions: they go or come back with it.
        if (await _context.Set<ContentNode>().AnyAsync(n => n.Id == itemNodeId && n.IsDeleted, ct))
            return true;

        if (await _tree.GetItemZoneAsync(itemNodeId, ct) == zoneNodeId)
        {
            ContentWriteResult sentHome;
            using (_changeSetScope.UseChangeNote("Returned to its published zone"))
                sentHome = await _itemStore.RestoreAsync(publishedOutside.Value, ct);

            // Its current draft would otherwise be left pointing at a zone that is going.
            if (!sentHome.Success)
            {
                _logger.Warning(
                    "Could not return item {ItemNodeId} to its published zone ({Error}); zone {ZoneNodeId} was not deleted.",
                    itemNodeId, sentHome.ErrorMessage, zoneNodeId);
                return false;
            }
        }

        var strayVersionIds = await _context.Set<ContentZoneItemDTO>()
            .AsNoTracking()
            .Where(i => i.Version.NodeId == itemNodeId && i.Version.RecycleBinEntryId == null)
            .Where(ZoneRelations.InZone(zoneNodeId))
            .Select(i => i.VersionId)
            .ToListAsync(ct);
        foreach (var versionId in strayVersionIds)
        {
            if (!await _itemStore.DeleteVersionAsync(versionId, ct))
            {
                _logger.Warning(
                    "Could not delete version {VersionId} of item {ItemNodeId}; zone {ZoneNodeId} was not deleted.",
                    versionId, itemNodeId, zoneNodeId);
                return false;
            }
        }
        return true;
    }

    private Task<List<Guid>> ItemNodeIdsInZoneAsync(Guid zoneNodeId, CancellationToken ct)
        => _context.Set<ContentZoneItemDTO>()
            .AsNoTracking()
            .Where(ZoneRelations.InZone(zoneNodeId))
            .Select(i => i.Version.NodeId)
            .Distinct()
            .ToListAsync(ct);

    private async Task<Guid?> PublishedVersionOutsideAsync(Guid itemNodeId, Guid zoneNodeId, CancellationToken ct)
        => await _context.Set<ContentZoneItemDTO>()
            .AsNoTracking()
            .Where(i => i.Version.NodeId == itemNodeId
                     && i.Version.State == ContentVersionState.Published
                     && !i.Version.Relations.Any(r => r.Name == ZoneRelations.Zone && r.TargetNodeId == zoneNodeId))
            .Select(i => (Guid?)i.VersionId)
            .FirstOrDefaultAsync(ct);

    private async Task<ContentZoneDTO?> ResolveZoneAsync(Guid zoneNodeId, CancellationToken ct)
    {
        using var _ = UseDefaultZoneVariant();
        return await _zoneStore.GetAsync(zoneNodeId, ct)
            ?? await _zoneStore.GetCurrentDraftAsync(zoneNodeId, ct);
    }

    private static ContentZoneDTO NewZone(string name)
        => new()
        {
            Version = new ContentVersion
            {
                Title = name,
                Node = new ContentNode()
            },
            Name = name
        };
}
