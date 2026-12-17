using Microsoft.EntityFrameworkCore;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Variants;

namespace WebWayCMS.Data.Services;

/// <summary>
/// Read-only queries over the zone trees that hang off roots — pages and page layouts (the "page" in the member
/// names): a root's zones (and the zones nested in their items, level by level), the roots a zone belongs to, and
/// the items a root shows live or in draft. Shared by <see cref="ContentZoneService"/>, <see cref="PageHistoryService"/> and
/// <see cref="PageHistoryRecorder"/> so none of them depends on another.
/// </summary>
public sealed class PageZoneTree
{
    private readonly CmsDbContext _context;
    private readonly IContentVariantScope _variantScope;

    /// <param name="variantScope">
    /// The write/read variant for item placement (the admin's culture/segment); null (unit tests) is the default
    /// variant. Zone ownership and the root rows stay the default variant (they are invariant).
    /// </param>
    public PageZoneTree(CmsDbContext context, IContentVariantScope? variantScope = null)
    {
        _context = context ?? throw new ArgumentNullException(nameof(context));
        _variantScope = variantScope ?? new ContentVariantScope();
    }

    /// <summary>The variant item placement (zone, ordinal, active state) is read in.</summary>
    public ContentVariant Variant => _variantScope.Current;

    /// <summary>
    /// The current draft of every item (not deleted) as the current variant sees it: the draft of the first variant
    /// in its fallback chain that has one (<see cref="ContentVariantFallback"/>: the variant, its culture without the
    /// segment, the culture's enabled parents, the default), the same fallback a visitor reading that variant gets. So
    /// a translation's zone editor works on the structure it shows (an untranslated widget keeps its fallback's
    /// placement until a write in the translation copies it there). In the default variant it is the plain
    /// current-draft query.
    /// </summary>
    public IQueryable<ContentZoneItemDTO> CurrentDraftItems()
    {
        var variant = Variant;
        if (variant == ContentVariant.Default)
            return OwnCurrentDraftItems();

        return _context.Set<ContentZoneItemDTO>()
            .AsNoTracking()
            .CurrentDraftsIn(ContentVariantFallback.ChainFor(variant, _context.SiteCultures));
    }

    /// <summary>
    /// Items whose current draft is in the current variant itself (not deleted), with no fallback: what the variant's
    /// own publish, pending-changes check and page-set history cover.
    /// </summary>
    public IQueryable<ContentZoneItemDTO> OwnCurrentDraftItems()
        => _context.Set<ContentZoneItemDTO>()
            .AsNoTracking()
            .CurrentDrafts(Variant);

    /// <summary>
    /// Every zone's owner, from the current draft of its <see cref="ZoneRelations.Owner"/> relation (ownership
    /// never changes, so the current draft speaks for every version). An ownerless zone (a global zone of an older
    /// release) has no row. The owner is a container item when its node is a zone item, else the root (a page or a
    /// page layout, <see cref="OwnedZone.ParentPageNodeId"/>): an owner node that is gone keeps its zone root-owned.
    /// </summary>
    public IQueryable<OwnedZone> ZoneOwners()
        => from v in _context.Set<ContentVersion>().AsNoTracking().CurrentDrafts(ContentVariant.Default)
           from r in v.Relations
           where r.Name == ZoneRelations.Owner
           join n in _context.Set<ContentNode>() on r.TargetNodeId equals n.Id into owners
           from n in owners.DefaultIfEmpty()
           let isItem = n != null && n.ContentTypeKey == ZoneRelations.ItemContentType
           select new OwnedZone
           {
               ZoneNodeId = v.NodeId,
               SlotName = r.Qualifier,
               ParentPageNodeId = isItem ? null : r.TargetNodeId,
               ParentItemNodeId = isItem ? r.TargetNodeId : null
           };

    /// <summary>Page rows in the default variant (not deleted): each page's versions, drafts and published alike.</summary>
    public IQueryable<PageDTO> Pages() => Pages(ContentVariant.Default);

    /// <summary>Page rows in one variant (not deleted).</summary>
    public IQueryable<PageDTO> Pages(ContentVariant variant)
        => _context.Set<PageDTO>()
            .AsNoTracking()
            .InVariant(variant)
            .Where(p => !p.Version.Node.IsDeleted);

    /// <summary>Page layout rows in the default variant (not deleted).</summary>
    public IQueryable<PageLayoutDTO> PageLayouts() => PageLayouts(ContentVariant.Default);

    /// <summary>Page layout rows in one variant (not deleted).</summary>
    public IQueryable<PageLayoutDTO> PageLayouts(ContentVariant variant)
        => _context.Set<PageLayoutDTO>()
            .AsNoTracking()
            .InVariant(variant)
            .Where(p => !p.Version.Node.IsDeleted);

    /// <summary>The current draft of root <paramref name="rootNodeId"/> (a page or a page layout) in the current variant, or null.</summary>
    public async Task<IVersionedContent?> GetRootCurrentDraftAsync(Guid rootNodeId, CancellationToken ct = default)
        => await Pages(Variant).FirstOrDefaultAsync(p => p.Version.NodeId == rootNodeId && p.Version.IsCurrentDraft, ct) as IVersionedContent
           ?? await PageLayouts(Variant).FirstOrDefaultAsync(p => p.Version.NodeId == rootNodeId && p.Version.IsCurrentDraft, ct);

    /// <summary>The published version of root <paramref name="rootNodeId"/> in the current variant, or null.</summary>
    public async Task<IVersionedContent?> GetRootPublishedAsync(Guid rootNodeId, CancellationToken ct = default)
        => await Pages(Variant).FirstOrDefaultAsync(p => p.Version.NodeId == rootNodeId && p.Version.State == ContentVersionState.Published, ct) as IVersionedContent
           ?? await PageLayouts(Variant).FirstOrDefaultAsync(p => p.Version.NodeId == rootNodeId && p.Version.State == ContentVersionState.Published, ct);

    /// <summary>The current drafts and published versions of the roots (pages and page layouts) among <paramref name="rootNodeIds"/>, in the current variant.</summary>
    public async Task<List<IVersionedContent>> GetRootDraftsAndPublishedAsync(IReadOnlyCollection<Guid> rootNodeIds, CancellationToken ct = default)
    {
        var pages = await Pages(Variant)
            .Where(p => rootNodeIds.Contains(p.Version.NodeId)
                     && (p.Version.IsCurrentDraft || p.Version.State == ContentVersionState.Published))
            .ToListAsync(ct);
        var layouts = await PageLayouts(Variant)
            .Where(p => rootNodeIds.Contains(p.Version.NodeId)
                     && (p.Version.IsCurrentDraft || p.Version.State == ContentVersionState.Published))
            .ToListAsync(ct);
        return [.. pages, .. layouts];
    }

    /// <summary>
    /// The zone an item's current draft sits in, or null when the item no longer exists. Resolving from
    /// the draft is safe for every caller: moves are limited to one page's tree, so an item's draft and
    /// published placements always resolve to the same owning page.
    /// </summary>
    public async Task<Guid?> GetItemZoneAsync(Guid itemNodeId, CancellationToken ct = default)
        => await CurrentDraftItems()
            .Where(i => i.Version.NodeId == itemNodeId)
            .Select(i => (Guid?)i.Version.Relations.Where(r => r.Name == ZoneRelations.Zone).Select(r => r.TargetNodeId).FirstOrDefault())
            .FirstOrDefaultAsync(ct);

    /// <summary>
    /// Walks a zone up to its root: zone → owner → page or page layout, or → owning item → that item's zone, and so
    /// on. Returns the root (null for an ownerless, orphaned, or cyclic zone) and every container item passed.
    /// </summary>
    public async Task<(Guid? PageNodeId, HashSet<Guid> OwnerItemNodeIds)> WalkUpAsync(Guid zoneNodeId, CancellationToken ct = default)
    {
        var owners = new HashSet<Guid>();
        var visited = new HashSet<Guid>();
        Guid? currentZoneId = zoneNodeId;

        while (currentZoneId.HasValue)
        {
            if (!visited.Add(currentZoneId.Value))
                return (null, owners);

            var assignment = await ZoneOwners()
                .FirstOrDefaultAsync(a => a.ZoneNodeId == currentZoneId.Value, ct);

            if (assignment == null)
                return (null, owners);

            if (assignment.ParentPageNodeId.HasValue)
                return (assignment.ParentPageNodeId.Value, owners);

            if (!assignment.ParentItemNodeId.HasValue)
                return (null, owners);

            owners.Add(assignment.ParentItemNodeId.Value);
            currentZoneId = await GetItemZoneAsync(assignment.ParentItemNodeId.Value, ct);
        }

        return (null, owners);
    }

    /// <summary>
    /// Every page whose zone tree holds the zone (following owners up, and an item's draft and published
    /// placement alike). Empty for an ownerless zone.
    /// </summary>
    public async Task<List<Guid>> GetPagesForZoneAsync(Guid zoneNodeId, CancellationToken ct = default)
    {
        var pages = new HashSet<Guid>();
        var visited = new HashSet<Guid>();
        var frontier = new List<Guid> { zoneNodeId };

        while (frontier.Count > 0)
        {
            var zoneIds = frontier.Where(visited.Add).ToList();
            var assignments = await ZoneOwners()
                .Where(a => zoneIds.Contains(a.ZoneNodeId))
                .Select(a => new { a.ParentPageNodeId, a.ParentItemNodeId })
                .ToListAsync(ct);

            pages.UnionWith(assignments.Where(a => a.ParentPageNodeId.HasValue).Select(a => a.ParentPageNodeId!.Value));

            var ownerItemIds = assignments.Where(a => a.ParentItemNodeId.HasValue).Select(a => a.ParentItemNodeId!.Value).ToList();
            frontier = await CurrentDraftItems()
                .Where(i => ownerItemIds.Contains(i.Version.NodeId))
                .Select(ZoneRelations.ZoneOf)
                .Distinct()
                .ToListAsync(ct);
        }

        return pages.ToList();
    }

    /// <summary>Every zone in the page's tree (any version of an item counts as holding a nested zone).</summary>
    public async Task<List<Guid>> GetZoneTreeNodeIdsAsync(Guid pageNodeId, CancellationToken ct = default)
        => (await WalkZoneTreesAsync([pageNodeId], ct)).Select(x => x.ZoneNodeId).Distinct().ToList();

    /// <summary>
    /// Every zone under each of the given pages, as (zone, page) pairs in breadth-first order: the pages'
    /// directly assigned zones, then the zones nested in their items, level by level. Only the current
    /// frontier is queried, so the cost follows the size of these pages' trees, not the whole zone table.
    /// Items are matched on any version, so a moved item's draft and published zones both count. The
    /// visited set guards against cycles.
    /// </summary>
    public async Task<List<(Guid ZoneNodeId, Guid PageNodeId)>> WalkZoneTreesAsync(
        IReadOnlyCollection<Guid> pageNodeIds, CancellationToken ct = default)
    {
        var result = new List<(Guid ZoneNodeId, Guid PageNodeId)>();
        var visited = new HashSet<(Guid, Guid)>();

        var frontier = (await ZoneOwners()
                .Where(a => a.ParentPageNodeId != null && pageNodeIds.Contains(a.ParentPageNodeId.Value))
                .Select(a => new { a.ZoneNodeId, PageNodeId = a.ParentPageNodeId!.Value })
                .ToListAsync(ct))
            .Select(x => (ContentZoneNodeId: x.ZoneNodeId, x.PageNodeId))
            .ToList();

        while (frontier.Count > 0)
        {
            var added = frontier.Where(visited.Add).ToList();
            result.AddRange(added);

            var zoneIds = added.Select(x => x.ContentZoneNodeId).Distinct().ToList();
            var itemZones = await _context.Set<ContentZoneItemDTO>()
                .AsNoTracking()
                .Where(ZoneRelations.InZones(zoneIds))
                .Select(i => new
                {
                    i.Version.NodeId,
                    ContentZoneNodeId = i.Version.Relations.Where(r => r.Name == ZoneRelations.Zone).Select(r => r.TargetNodeId).FirstOrDefault()
                })
                .Distinct()
                .ToListAsync(ct);
            var itemIds = itemZones.Select(x => x.NodeId).Distinct().ToList();
            if (itemIds.Count == 0)
                break;

            var nested = await ZoneOwners()
                .Where(a => a.ParentItemNodeId != null && itemIds.Contains(a.ParentItemNodeId.Value))
                .Select(a => new { ContentZoneNodeId = a.ZoneNodeId, ItemNodeId = a.ParentItemNodeId!.Value })
                .ToListAsync(ct);

            // A nested zone belongs to every page whose tree holds an item owning it.
            frontier = (from n in nested
                        join iz in itemZones on n.ItemNodeId equals iz.NodeId
                        join z in added on iz.ContentZoneNodeId equals z.ContentZoneNodeId
                        select (n.ContentZoneNodeId, z.PageNodeId))
                .Distinct()
                .ToList();
        }

        return result;
    }

    /// <summary>The active, published items the page shows live (see <see cref="WalkActiveItemsAsync"/>).</summary>
    public Task<List<ContentZoneItemDTO>> GetLiveTreeItemsAsync(Guid pageNodeId, CancellationToken ct = default)
        => WalkActiveItemsAsync(pageNodeId, ContentReadMode.Published, ct);

    /// <summary>The active current drafts the page shows in its editor (see <see cref="WalkActiveItemsAsync"/>).</summary>
    public Task<List<ContentZoneItemDTO>> GetDraftTreeItemsAsync(Guid pageNodeId, CancellationToken ct = default)
        => WalkActiveItemsAsync(pageNodeId, ContentReadMode.Draft, ct);

    /// <summary>The live tree items whose selected version belongs to the current variant itself.</summary>
    public async Task<List<ContentZoneItemDTO>> GetOwnLiveTreeItemsAsync(Guid pageNodeId, CancellationToken ct = default)
        => (await GetLiveTreeItemsAsync(pageNodeId, ct)).Where(i => IsOwnVariant(i.Version)).ToList();

    /// <summary>The draft tree items whose selected version belongs to the current variant itself.</summary>
    public async Task<List<ContentZoneItemDTO>> GetOwnDraftTreeItemsAsync(Guid pageNodeId, CancellationToken ct = default)
        => (await GetDraftTreeItemsAsync(pageNodeId, ct)).Where(i => IsOwnVariant(i.Version)).ToList();

    private bool IsOwnVariant(ContentVersion version)
        => version.Culture == Variant.Culture && version.Segment == Variant.Segment;

    /// <summary>
    /// The active items (at the version <paramref name="mode"/> selects) in the page's zones, then in
    /// the zones those items own, level by level. Each item is read from the best variant of the current
    /// variant's fallback chain that has a version in that mode, so an untranslated container still exposes
    /// its translated nested content. An inactive (removed) container is not rendered, so the items nested in
    /// it are not part of what the page shows.
    /// </summary>
    private async Task<List<ContentZoneItemDTO>> WalkActiveItemsAsync(
        Guid pageNodeId, ContentReadMode mode, CancellationToken ct)
    {
        var items = new List<ContentZoneItemDTO>();
        var visited = new HashSet<Guid>();
        var chain = ContentVariantFallback.ChainFor(Variant, _context.SiteCultures);
        var activeQuery = mode == ContentReadMode.Draft
            ? _context.Set<ContentZoneItemDTO>().AsNoTracking().CurrentDraftsIn(chain)
            : _context.Set<ContentZoneItemDTO>().AsNoTracking().PublishedIn(chain);

        var frontier = await ZoneOwners()
            .Where(a => a.ParentPageNodeId == pageNodeId)
            .Select(a => a.ZoneNodeId)
            .ToListAsync(ct);

        while (frontier.Count > 0)
        {
            var zoneIds = frontier.Where(visited.Add).ToList();
            var level = await activeQuery
                .Where(ZoneRelations.InZones(zoneIds))
                .Where(i => i.IsActive)
                .ToListAsync(ct);
            items.AddRange(level);

            var ownerIds = level.Select(i => i.Version.NodeId).ToList();
            frontier = await ZoneOwners()
                .Where(a => a.ParentItemNodeId != null && ownerIds.Contains(a.ParentItemNodeId.Value))
                .Select(a => a.ZoneNodeId)
                .ToListAsync(ct);
            frontier = frontier.Where(id => !visited.Contains(id)).ToList();
        }

        return items;
    }

    /// <summary>
    /// The pages (among <paramref name="pageNodeIds"/>) whose zone tree differs from what is live. A
    /// current draft counts only when its content or placement differs from the item's published version
    /// — a draft equal to it (left by a discard or a revert) does not — and an inactive item that never
    /// went live is not a change either.
    /// </summary>
    public async Task<HashSet<Guid>> GetPagesWithPendingZoneChangesAsync(IEnumerable<Guid> pageNodeIds, CancellationToken ct = default)
    {
        var pageIds = pageNodeIds.ToList();
        if (pageIds.Count == 0)
            return [];

        var tree = await WalkZoneTreesAsync(pageIds, ct);
        var zoneIds = tree.Select(x => x.ZoneNodeId).Distinct().ToList();

        var drafts = await OwnCurrentDraftItems()
            .Where(ZoneRelations.InZones(zoneIds))
            .Where(i => i.Version.State != ContentVersionState.Published)
            .ToListAsync(ct);
        if (drafts.Count == 0)
            return [];

        var nodeIds = drafts.Select(i => i.Version.NodeId).ToList();
        var published = (await _context.Set<ContentZoneItemDTO>()
                .AsNoTracking()
                .InVariant(Variant)
                .Where(i => nodeIds.Contains(i.Version.NodeId) && i.Version.State == ContentVersionState.Published)
                .ToListAsync(ct))
            .ToDictionary(i => i.Version.NodeId);

        var pendingZones = drafts
            .Where(d => published.TryGetValue(d.Version.NodeId, out var live)
                ? !PageSetEquality.ItemsEqual(live, d)
                : d.IsActive)
            .Select(d => d.ContentZoneNodeId)
            .ToHashSet();

        return tree.Where(x => pendingZones.Contains(x.ZoneNodeId)).Select(x => x.PageNodeId).ToHashSet();
    }
}
