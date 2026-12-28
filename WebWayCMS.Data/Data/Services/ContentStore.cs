using System.Linq.Expressions;

using Microsoft.EntityFrameworkCore;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Caching;
using WebWayCMS.Data.Services.ContentTypes;
using WebWayCMS.Data.Services.Hooks;
using WebWayCMS.Data.Services.Lifecycle;
using WebWayCMS.Data.Services.Permissions;
using WebWayCMS.Data.Services.RecycleBin;
using WebWayCMS.Data.Services.Variants;

namespace WebWayCMS.Data.Services;

/// <summary>
/// The single write/read engine for a versioned content type. Enforces the two versioning
/// invariants in code (the unique indexes are the DB backstop): exactly one
/// <see cref="ContentVersion.IsCurrentDraft"/> per variant, and at most one
/// <see cref="ContentVersionState.Published"/> per variant.
/// </summary>
public class ContentStore<T> : IContentStore<T>, IRecycleBinWriter where T : class, IVersionedContent
{
    public const string StaleVersionMessage = "This item was changed by someone else since you opened it.";
    public const string AlreadyExistsMessage = "An item with this id already exists.";
    public const string TenantContainmentMessage = "A tenant-wide item cannot be contained under a site item.";
    public const string NotFoundMessage = "Content item not found.";

    /// <summary>The change note of a variant's first version when no ambient note names the change.</summary>
    public const string VariantCreatedNote = "Variant created";

    private readonly CmsDbContext _context;
    private readonly DbSet<T> _set;
    private readonly DbSet<ContentVersion> _versions;
    private readonly DbSet<ContentNode> _nodes;
    private readonly IContentReadContext _readContext;
    private readonly IChangeSetScope _changeSetScope;
    private readonly IContentUserContext _userContext;
    private readonly string _contentTypeKey;
    private readonly ContainmentVisibility _visibility;
    private readonly IContentReadCache? _readCache;
    private readonly IContentChangeRecorder? _recorder;
    private readonly IContentVariantScope _variantScope;
    private readonly IContentLifecycle _lifecycle;
    private readonly InvariantFieldMap _invariants;
    private readonly ContentStoreHooks _hooks;
    private readonly IContentTypeRegistry? _contentTypes;
    private readonly ContentTypeScope _contentTypeScope;
    private readonly IContentPermissionFilters? _readFilters;

    /// <param name="visibility">
    /// The request's shared containment filter; when omitted the store uses its own (same rule, its own memo).
    /// </param>
    /// <param name="readCache">
    /// Caches the published-mode reads (see <see cref="PublishedCachedAsync{TValue}"/>); null when caching
    /// is disabled.
    /// </param>
    /// <param name="recorder">
    /// Told about every successful write (the content lifecycle gate); null records nothing.
    /// </param>
    /// <param name="contentTypes">
    /// The installed content types, so a save keeps a relation to a type that is not installed
    /// (<see cref="KeepUninstalledTargetsAsync"/>); null clears it like any other.
    /// </param>
    /// <param name="readFilters">Narrows list, picker and count reads to what the user may view; null filters nothing.</param>
    public ContentStore(
        CmsDbContext context,
        IContentReadContext readContext,
        IChangeSetScope changeSetScope,
        IContentUserContext userContext,
        string contentTypeKey,
        ContainmentVisibility? visibility = null,
        IContentReadCache? readCache = null,
        IContentChangeRecorder? recorder = null,
        IContentVariantScope? variantScope = null,
        IContentLifecycle? lifecycle = null,
        InvariantFieldMap? invariants = null,
        ContentStoreHooks? hooks = null,
        IContentTypeRegistry? contentTypes = null,
        ContentTypeScope scope = ContentTypeScope.Site,
        IContentPermissionFilters? readFilters = null)
    {
        _context = context ?? throw new ArgumentNullException(nameof(context));
        _readContext = readContext ?? throw new ArgumentNullException(nameof(readContext));
        _changeSetScope = changeSetScope ?? throw new ArgumentNullException(nameof(changeSetScope));
        _userContext = userContext ?? throw new ArgumentNullException(nameof(userContext));
        _contentTypeKey = contentTypeKey ?? throw new ArgumentNullException(nameof(contentTypeKey));
        _visibility = visibility ?? new ContainmentVisibility(context, readContext);
        _readCache = readCache;
        _recorder = recorder;
        _variantScope = variantScope ?? new ContentVariantScope();
        _lifecycle = lifecycle ?? PassThroughContentLifecycle.Instance;
        _invariants = invariants ?? InvariantFieldMap.Empty;
        _hooks = hooks ?? ContentStoreHooks.None;
        _contentTypes = contentTypes;
        _contentTypeScope = scope;
        _readFilters = readFilters;

        _set = _context.Set<T>();
        _versions = _context.Set<ContentVersion>();
        _nodes = _context.Set<ContentNode>();
    }

    /// <summary>The variant this store's writes belong to (ambient scope, else the default variant).</summary>
    private ContentVariant Variant => _variantScope.Current;

    // ─── read-context aware ───────────────────────────────────────────────────
    // Every read here also drops items whose containment parent is not visible in the read context.
    // In Published mode the filtered result is read through the content cache (it is the only
    // deterministic read context: Draft is per request, Snapshot is governed) — never in Draft or
    // Snapshot, and never for admin reads.

    public async Task<T?> GetAsync(Guid nodeId, CancellationToken ct = default)
        => await PublicAsync(await PublishedCachedAsync(
            $"get:{nodeId}",
            async token => await _visibility.FilterVisibleAsync(
                await OverlayInvariantsAsync(await _set.AsNoTracking()
                    .AtReadContext(_readContext)
                    .FirstOrDefaultAsync(e => e.Version.NodeId == nodeId, token), token), token),
            ct), ct);

    public async Task<List<T>> GetAllAsync(CancellationToken ct = default)
        => await PublicAsync(await PublishedCachedAsync(
            "all",
            async token => await _visibility.FilterVisibleAsync(
                await OverlayInvariantsAsync(await _set.AsNoTracking()
                    .AtReadContext(_readContext)
                    .OrderByDescending(e => e.Version.CreatedUtc)
                    .ToListAsync(token), token), token),
            ct), ct);

    public async Task<T?> GetBySlugAsync(string slug, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(slug))
            return null;
        // Slugs are unique only between current drafts, so several versions in this read context can share
        // one: filter every candidate, or a hidden first match would hide a visible one.
        return (await PublicAsync(await PublishedCachedAsync(
            $"slug:{slug}",
            async token => await _visibility.FilterVisibleAsync(
                await OverlayInvariantsAsync(await _set.AsNoTracking()
                    .AtReadContext(_readContext)
                    .Where(e => e.Version.Slug == slug)
                    .OrderByDescending(e => e.Version.CreatedUtc)
                    .ToListAsync(token), token), token),
            ct), ct)).FirstOrDefault();
    }

    public async Task<List<T>> FindAsync(Expression<Func<T, bool>> predicate, CancellationToken ct = default)
        => await PublicAsync(await _visibility.FilterVisibleAsync(
            await OverlayInvariantsAsync(await _set.AsNoTracking()
                .AtReadContext(_readContext)
                .Where(predicate)
                .OrderByDescending(e => e.Version.CreatedUtc)
                .ToListAsync(ct), ct), ct), ct);

    public async Task<List<T>> FindRelatedAsync(string name, Guid targetNodeId, CancellationToken ct = default)
        => await PublicAsync(await PublishedCachedAsync(
            $"related:{name}:{targetNodeId}",
            async token => await _visibility.FilterVisibleAsync(
                await OverlayInvariantsAsync(await RelatedQuery(name, targetNodeId).ToListAsync(token), token), token),
            ct), ct);

    /// <summary>
    /// What the visitor may view of a read-context read, when the public site's reads are checked
    /// (<see cref="IContentPermissionFilters.UsePublic"/>): after the shared cache, never inside it.
    /// </summary>
    private async Task<List<T>> PublicAsync(List<T> items, CancellationToken ct)
        => _readFilters is { IsPublic: true } ? await _readFilters.VisibleAsync(_contentTypeKey, items, ct) : items;

    private async Task<T?> PublicAsync(T? item, CancellationToken ct)
        => item == null ? null : (await PublicAsync([item], ct)).FirstOrDefault();

    /// <summary>
    /// The query behind <see cref="FindRelatedAsync"/>. The item returned is the read-context version, so a
    /// translated list shows translated titles; membership follows <see cref="RelationPredicates.HasVariantRelation{T}"/>
    /// (rows the default variant owns come from the node's default version, a variant-only node's own rows stand).
    /// The zone placement varies per variant and a snapshot pins its captured versions, so both match the selected
    /// version's own rows, as does a default-only read (the plain predicate, the previous SQL).
    /// </summary>
    private IQueryable<T> RelatedQuery(string name, Guid targetNodeId)
    {
        var query = _set.AsNoTracking().AtReadContext(_readContext);
        if (_readContext.Variants.IsSingleEntry
            || _readContext.Mode == ContentReadMode.Snapshot
            || name == ZoneRelations.Zone)
            return query.Where(RelationPredicates.RelatesTo<T>(name, targetNodeId))
                        .OrderBy(RelationPredicates.OrdinalOf<T>(name, targetNodeId))
                        .ThenByDescending(e => e.Version.CreatedUtc);

        var invariant = IsInvariantRelation(name);
        return query.Where(RelationPredicates.HasVariantRelation<T>(name, [targetNodeId], _readContext.Mode, invariant))
                    .OrderBy(RelationPredicates.VariantOrdinalOf<T>(name, targetNodeId, _readContext.Mode, invariant))
                    .ThenByDescending(e => e.Version.CreatedUtc);
    }

    /// <summary>
    /// The one read-through: Published mode with a cache runs the load under
    /// <see cref="IContentReadCache"/> (keyed by type, read, args and variant, prefixed with the
    /// generation by the cache itself); anything else runs the load directly — including any read
    /// while a transaction is open (see <see cref="CmsDbContext.HasOpenTransaction"/>).
    /// </summary>
    private Task<TValue> PublishedCachedAsync<TValue>(
        string suffix, Func<CancellationToken, ValueTask<TValue>> load, CancellationToken ct)
        => _readContext.Mode == ContentReadMode.Published && _readCache != null && !_context.HasOpenTransaction
            ? _readCache.GetOrCreateAsync($"{_contentTypeKey}:{suffix}:{_readContext.Variants.Key}:{_context.CurrentSiteId}", load, ct)
            : load(ct).AsTask();

    // ─── version-explicit ─────────────────────────────────────────────────────

    public Task<T?> GetVersionAsync(Guid versionId, CancellationToken ct = default)
        => OutOfBin().FirstOrDefaultAsync(e => e.VersionId == versionId, ct);

    public Task<List<T>> GetAllVersionsAsync(Guid nodeId, CancellationToken ct = default)
        => OutOfBin()
               .Where(e => e.Version.NodeId == nodeId)
               .OrderByDescending(e => e.Version.VersionNumber)
               .ToListAsync(ct);

    /// <summary>Every version but those in the recycle bin: a binned item's, and a binned translation's of a live item.</summary>
    private IQueryable<T> OutOfBin()
        => _set.AsNoTracking().Where(e => e.Version.RecycleBinEntryId == null && !e.Version.Node.IsDeleted);

    // ─── current-draft reads (admin) ──────────────────────────────────────────

    public async Task<T?> GetCurrentDraftAsync(Guid nodeId, CancellationToken ct = default)
        => await OverlayInvariantsAsync(
            await CurrentDrafts().FirstOrDefaultAsync(e => e.Version.NodeId == nodeId, ct),
            ContentReadMode.Draft, null, ct);

    public async Task<T?> GetCurrentDraftBySlugAsync(string slug, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(slug))
            return null;
        return await OverlayInvariantsAsync(
            await CurrentDrafts().FirstOrDefaultAsync(e => e.Version.Slug == slug, ct),
            ContentReadMode.Draft, null, ct);
    }

    public async Task<List<T>> GetAllCurrentDraftsAsync(CancellationToken ct = default)
        => await OverlayInvariantsAsync(await (await ListedAsync(CurrentDrafts(), ct))
               .OrderByDescending(e => e.Version.CreatedUtc)
               .ToListAsync(ct), ContentReadMode.Draft, null, ct);

    public async Task<List<T>> FindCurrentDraftsAsync(Expression<Func<T, bool>> predicate, CancellationToken ct = default)
        => await OverlayInvariantsAsync(await (await ListedAsync(CurrentDrafts(), ct))
               .Where(predicate)
               .OrderByDescending(e => e.Version.CreatedUtc)
               .ToListAsync(ct), ContentReadMode.Draft, null, ct);

    public async Task<List<T>> FindCurrentDraftsRelatedAsync(string name, Guid targetNodeId, CancellationToken ct = default)
        => await OverlayInvariantsAsync(await (await ListedAsync(CurrentDrafts(), ct))
               .Where(DraftRelatesTo(name, targetNodeId))
               .OrderBy(DraftOrdinalOf(name, targetNodeId))
               .ThenByDescending(e => e.Version.CreatedUtc)
               .ToListAsync(ct), ContentReadMode.Draft, null, ct);

    public async Task<List<T>> FindCurrentDraftsWithoutRelationAsync(string name, CancellationToken ct = default)
        => await OverlayInvariantsAsync(await (await ListedAsync(CurrentDrafts(), ct))
               .Where(DraftLacks(name))
               .OrderByDescending(e => e.Version.CreatedUtc)
               .ToListAsync(ct), ContentReadMode.Draft, null, ct);

    public Task<ContentPage<T>> GetCurrentDraftsPageAsync(int skip, int take, CancellationToken ct = default)
        => PageAsync(CurrentDrafts(), q => q.OrderByDescending(e => e.Version.CreatedUtc).ThenBy(e => e.Version.NodeId), skip, take, ct);

    public Task<ContentPage<T>> FindCurrentDraftsRelatedPageAsync(string name, Guid targetNodeId, int skip, int take, CancellationToken ct = default)
        => PageAsync(
            CurrentDrafts().Where(DraftRelatesTo(name, targetNodeId)),
            q => q.OrderBy(DraftOrdinalOf(name, targetNodeId))
                  .ThenByDescending(e => e.Version.CreatedUtc)
                  .ThenBy(e => e.Version.NodeId),
            skip, take, ct);

    public Task<ContentPage<T>> FindCurrentDraftsWithoutRelationPageAsync(string name, int skip, int take, CancellationToken ct = default)
        => PageAsync(
            CurrentDrafts().Where(DraftLacks(name)),
            q => q.OrderByDescending(e => e.Version.CreatedUtc).ThenBy(e => e.Version.NodeId),
            skip, take, ct);

    public async Task<List<T>> FindCurrentDraftsRelatedToAnyAsync(string name, IReadOnlyCollection<Guid> targetNodeIds, CancellationToken ct = default)
    {
        if (targetNodeIds.Count == 0)
            return [];
        return await OverlayInvariantsAsync(await (await ListedAsync(CurrentDrafts(), ct))
               .Where(DraftRelatesTo(name, targetNodeIds))
               .OrderByDescending(e => e.Version.CreatedUtc)
               .ToListAsync(ct), ContentReadMode.Draft, null, ct);
    }

    public async Task<List<T>> GetAllCurrentDraftsInChainAsync(CancellationToken ct = default)
    {
        var chain = CurrentDraftChain();
        if (chain.IsSingleEntry)
            return await GetAllCurrentDraftsAsync(ct);

        return await OverlayInvariantsAsync(await (await ListedAsync(_set.AsNoTracking().CurrentDraftsIn(chain), ct))
               .OrderByDescending(e => e.Version.CreatedUtc)
               .ToListAsync(ct), ContentReadMode.Draft, null, ct);
    }

    public Task<ContentPage<T>> GetCurrentDraftsInChainPageAsync(int skip, int take, CancellationToken ct = default)
    {
        var chain = CurrentDraftChain();
        return chain.IsSingleEntry
            ? GetCurrentDraftsPageAsync(skip, take, ct)
            : PageAsync(
                _set.AsNoTracking().CurrentDraftsIn(chain),
                q => q.OrderByDescending(e => e.Version.CreatedUtc).ThenBy(e => e.Version.NodeId),
                skip, take, ct);
    }

    public async Task<List<T>> FindCurrentDraftsRelatedToAnyInChainAsync(
        string name, IReadOnlyCollection<Guid> targetNodeIds, CancellationToken ct = default)
    {
        if (targetNodeIds.Count == 0)
            return [];

        var chain = CurrentDraftChain();
        if (chain.IsSingleEntry)
            return await FindCurrentDraftsRelatedToAnyAsync(name, targetNodeIds, ct);

        return await OverlayInvariantsAsync(await (await ListedAsync(_set.AsNoTracking().CurrentDraftsIn(chain), ct))
               .Where(DraftRelatesTo(name, targetNodeIds))
               .OrderByDescending(e => e.Version.CreatedUtc)
               .ToListAsync(ct), ContentReadMode.Draft, null, ct);
    }

    public Task<ContentPage<T>> FindCurrentDraftsWithoutRelationInChainPageAsync(
        string name, int skip, int take, CancellationToken ct = default)
    {
        var chain = CurrentDraftChain();
        return chain.IsSingleEntry
            ? FindCurrentDraftsWithoutRelationPageAsync(name, skip, take, ct)
            : PageAsync(
                _set.AsNoTracking().CurrentDraftsIn(chain).Where(DraftLacks(name)),
                q => q.OrderByDescending(e => e.Version.CreatedUtc).ThenBy(e => e.Version.NodeId),
                skip, take, ct);
    }

    public async Task<List<T>> FindCurrentDraftsRelatedInChainAsync(string name, Guid targetNodeId, CancellationToken ct = default)
    {
        var chain = CurrentDraftChain();
        if (chain.IsSingleEntry)
            return await FindCurrentDraftsRelatedAsync(name, targetNodeId, ct);

        return await OverlayInvariantsAsync(await (await ListedAsync(_set.AsNoTracking().CurrentDraftsIn(chain), ct))
               .Where(DraftRelatesTo(name, targetNodeId))
               .OrderBy(DraftOrdinalOf(name, targetNodeId))
               .ThenByDescending(e => e.Version.CreatedUtc)
               .ToListAsync(ct), ContentReadMode.Draft, null, ct);
    }

    public Task<ContentPage<T>> FindCurrentDraftsRelatedInChainPageAsync(
        string name, Guid targetNodeId, int skip, int take, CancellationToken ct = default)
    {
        var chain = CurrentDraftChain();
        return chain.IsSingleEntry
            ? FindCurrentDraftsRelatedPageAsync(name, targetNodeId, skip, take, ct)
            : PageAsync(
                _set.AsNoTracking().CurrentDraftsIn(chain).Where(DraftRelatesTo(name, targetNodeId)),
                q => q.OrderBy(DraftOrdinalOf(name, targetNodeId))
                      .ThenByDescending(e => e.Version.CreatedUtc)
                      .ThenBy(e => e.Version.NodeId),
                skip, take, ct);
    }

    private ContentVariantChain CurrentDraftChain()
        => ContentVariantFallback.ChainFor(Variant, _context.SiteCultures);

    /// <summary>Counts <paramref name="query"/>, then reads one normalized page of it in <paramref name="order"/>.</summary>
    private async Task<ContentPage<T>> PageAsync(
        IQueryable<T> query, Func<IQueryable<T>, IOrderedQueryable<T>> order, int skip, int take, CancellationToken ct)
    {
        (skip, take) = ContentPaging.Normalize(skip, take);
        query = await ListedAsync(query, ct);
        var total = await query.CountAsync(ct);
        var items = total <= skip
            ? []
            : await OverlayInvariantsAsync(await order(query).Skip(skip).Take(take).ToListAsync(ct),
                ContentReadMode.Draft, null, ct);
        return new ContentPage<T>(items, total, skip, take);
    }

    public async Task<Dictionary<Guid, int>> CountCurrentDraftsByRelationAsync(string name, CancellationToken ct = default)
    {
        if (!UsesVariantRelationRule(name))
            return await (await ListedAsync(CurrentDrafts(), ct))
                .SelectMany(e => e.Version.Relations)
                .Where(r => r.Name == name)
                .GroupBy(r => r.TargetNodeId)
                .Select(g => new { g.Key, Count = g.Count() })
                .ToDictionaryAsync(g => g.Key, g => g.Count, ct);

        // A translation's rows the default variant owns come from the node's default current draft (a variant-only
        // node keeps its own), the rule of HasVariantRelation; counted in memory, one row set per node.
        var invariant = IsInvariantRelation(name);
        var own = await (await ListedAsync(CurrentDrafts(), ct))
            .Select(e => new
            {
                e.Version.NodeId,
                Rows = e.Version.Relations.Where(r => r.Name == name)
                    .Select(r => new { r.TargetNodeId, r.Kind }).ToList()
            })
            .ToListAsync(ct);
        var nodeIds = own.Select(o => o.NodeId).ToList();
        var defaults = await _set.AsNoTracking()
            .CurrentDrafts(ContentVariant.Default)
            .Where(e => nodeIds.Contains(e.Version.NodeId))
            .Select(e => new
            {
                e.Version.NodeId,
                Rows = e.Version.Relations.Where(r => r.Name == name)
                    .Select(r => new { r.TargetNodeId, r.Kind }).ToList()
            })
            .ToDictionaryAsync(d => d.NodeId, d => d.Rows, ct);

        return own
            .SelectMany(o => defaults.TryGetValue(o.NodeId, out var owned)
                ? o.Rows.Where(r => !invariant && r.Kind != RelationKind.Containment)
                        .Concat(owned.Where(r => invariant || r.Kind == RelationKind.Containment))
                : o.Rows)
            .GroupBy(r => r.TargetNodeId)
            .ToDictionary(g => g.Key, g => g.Count());
    }

    public async Task<Dictionary<Guid, int>> CountCurrentDraftsByRelationInChainAsync(
        string name, CancellationToken ct = default)
    {
        var chain = CurrentDraftChain();
        if (chain.IsSingleEntry)
            return await CountCurrentDraftsByRelationAsync(name, ct);

        // One draft per node (the best variant of the chain that has one), so the count matches what the
        // chain-read list shows — the same variant-relation rule per row set as the plain count.
        if (!UsesVariantRelationRule(name))
            return await (await ListedAsync(_set.AsNoTracking().CurrentDraftsIn(chain), ct))
                .SelectMany(e => e.Version.Relations)
                .Where(r => r.Name == name)
                .GroupBy(r => r.TargetNodeId)
                .Select(g => new { g.Key, Count = g.Count() })
                .ToDictionaryAsync(g => g.Key, g => g.Count, ct);

        var invariant = IsInvariantRelation(name);
        var own = await (await ListedAsync(_set.AsNoTracking().CurrentDraftsIn(chain), ct))
            .Select(e => new
            {
                e.Version.NodeId,
                Rows = e.Version.Relations.Where(r => r.Name == name)
                    .Select(r => new { r.TargetNodeId, r.Kind }).ToList()
            })
            .ToListAsync(ct);
        var nodeIds = own.Select(o => o.NodeId).ToList();
        var defaults = await _set.AsNoTracking()
            .CurrentDrafts(ContentVariant.Default)
            .Where(e => nodeIds.Contains(e.Version.NodeId))
            .Select(e => new
            {
                e.Version.NodeId,
                Rows = e.Version.Relations.Where(r => r.Name == name)
                    .Select(r => new { r.TargetNodeId, r.Kind }).ToList()
            })
            .ToDictionaryAsync(d => d.NodeId, d => d.Rows, ct);

        return own
            .SelectMany(o => defaults.TryGetValue(o.NodeId, out var owned)
                ? o.Rows.Where(r => !invariant && r.Kind != RelationKind.Containment)
                        .Concat(owned.Where(r => invariant || r.Kind == RelationKind.Containment))
                : o.Rows)
            .GroupBy(r => r.TargetNodeId)
            .ToDictionary(g => g.Key, g => g.Count());
    }

    public async Task<Dictionary<TKey, int>> CountCurrentDraftsByAsync<TKey>(
        Expression<Func<T, TKey>> keySelector, CancellationToken ct = default)
        where TKey : notnull
        => await (await ListedAsync(CurrentDrafts(), ct))
               .GroupBy(keySelector)
               .Select(g => new { g.Key, Count = g.Count() })
               .ToDictionaryAsync(g => g.Key, g => g.Count, ct);

    /// <summary>
    /// <paramref name="query"/> narrowed to the items the current user may view, when reads are filtered
    /// (<see cref="IContentPermissionFilters.Use"/>): the admin's lists, pickers and counts, never a write or a read by id.
    /// </summary>
    private async Task<IQueryable<T>> ListedAsync(IQueryable<T> query, CancellationToken ct)
    {
        if (_readFilters == null)
            return query;
        var predicate = (await _readFilters.ForReadsAsync(_contentTypeKey, ct)).PredicateFor<T>();
        return predicate == null ? query : query.Where(predicate);
    }

    /// <summary>The current draft of every live node in the ambient write variant.</summary>
    private IQueryable<T> CurrentDrafts() => CurrentDrafts(Variant);

    private IQueryable<T> CurrentDrafts(ContentVariant variant)
        => _set.AsNoTracking().CurrentDrafts(variant);

    /// <summary>
    /// Whether a current-draft relation query for <paramref name="name"/> needs the variant rule: only in a
    /// non-default write scope, and never for the zone placement (it varies per variant). Otherwise the rows read
    /// are their own truth and the plain predicate (the previous SQL) applies.
    /// </summary>
    private bool UsesVariantRelationRule(string name)
        => Variant != ContentVariant.Default && name != ZoneRelations.Zone;

    /// <summary>Whether the default variant owns every row of <paramref name="name"/> (not only its containment rows).</summary>
    private bool IsInvariantRelation(string name) => _invariants.IsInvariantRelation(typeof(T), name);

    /// <summary>
    /// Current-draft membership: the scope variant's drafts are returned, matched by
    /// <see cref="RelationPredicates.HasVariantRelation{T}"/> in a translation scope, so a translation follows a move
    /// made in the default language while a variant-only node and the varying (reference, owned) rows stay its own.
    /// </summary>
    private Expression<Func<T, bool>> DraftRelatesTo(string name, IReadOnlyCollection<Guid> targets)
        => UsesVariantRelationRule(name)
            ? RelationPredicates.HasVariantRelation<T>(name, targets, ContentReadMode.Draft, IsInvariantRelation(name))
            : RelationPredicates.RelatesToAny<T>(name, targets);

    private Expression<Func<T, bool>> DraftRelatesTo(string name, Guid target)
        => UsesVariantRelationRule(name)
            ? RelationPredicates.HasVariantRelation<T>(name, [target], ContentReadMode.Draft, IsInvariantRelation(name))
            : RelationPredicates.RelatesTo<T>(name, target);

    private Expression<Func<T, bool>> DraftLacks(string name)
    {
        if (!UsesVariantRelationRule(name))
            return RelationPredicates.Lacks<T>(name);

        var has = RelationPredicates.HasVariantRelation<T>(name, null, ContentReadMode.Draft, IsInvariantRelation(name));
        return Expression.Lambda<Func<T, bool>>(Expression.Not(has.Body), has.Parameters);
    }

    private Expression<Func<T, int>> DraftOrdinalOf(string name, Guid target)
        => UsesVariantRelationRule(name)
            ? RelationPredicates.VariantOrdinalOf<T>(name, target, ContentReadMode.Draft, IsInvariantRelation(name))
            : RelationPredicates.OrdinalOf<T>(name, target);

    /// <summary>
    /// Copies the default variant's invariant members and relations onto a translation, read from the default's
    /// version in <paramref name="mode"/>. A snapshot read uses the default version the snapshot captured, else the
    /// default's published one (a translation's history entry captures only its own versions). A variant-only node
    /// has no default version, so its own values stand. Decided by the rows themselves, never by the request's chain:
    /// an admin draft read selects the write scope's variant whatever chain the request resolved. Returns
    /// <paramref name="rows"/> for chaining.
    /// </summary>
    private Task<List<T>> OverlayInvariantsAsync(List<T> rows, CancellationToken ct)
        => OverlayInvariantsAsync(rows, _readContext.Mode, _readContext.Snapshot, ct);

    private async Task<List<T>> OverlayInvariantsAsync(
        List<T> rows, ContentReadMode mode, ContentReadSnapshot? snapshot, CancellationToken ct)
    {
        var translations = rows.Where(e => !IsDefaultVariant(e.Version)).ToList();
        if (translations.Count == 0)
            return rows;

        var nodeIds = translations.Select(e => e.Version.NodeId).Distinct().ToList();
        var byNode = await DefaultVersionsAsync(nodeIds, mode, snapshot, ct);
        foreach (var row in translations)
        {
            if (!byNode.TryGetValue(row.Version.NodeId, out var fallback))
                continue;

            _invariants.CopyInvariants(typeof(T), fallback, row);
            OverlayInvariantRelations(fallback.Version, row.Version);
        }

        return rows;
    }

    /// <summary>The default variant's version of each node the overlay reads (see <see cref="OverlayInvariantsAsync(List{T}, ContentReadMode, ContentReadSnapshot?, CancellationToken)"/>).</summary>
    private async Task<Dictionary<Guid, T>> DefaultVersionsAsync(
        List<Guid> nodeIds, ContentReadMode mode, ContentReadSnapshot? snapshot, CancellationToken ct)
    {
        if (mode != ContentReadMode.Snapshot || snapshot == null)
        {
            var query = mode == ContentReadMode.Draft
                ? _set.AsNoTracking().CurrentDrafts(ContentVariant.Default)
                : _set.AsNoTracking().Published(ContentVariant.Default);
            return (await query.Where(e => nodeIds.Contains(e.Version.NodeId)).ToListAsync(ct))
                .ToDictionary(e => e.Version.NodeId);
        }

        var captured = snapshot.VersionIds;
        var candidates = await _set.AsNoTracking()
            .Where(e => nodeIds.Contains(e.Version.NodeId)
                     && e.Version.Culture == string.Empty
                     && e.Version.Segment == string.Empty
                     && !e.Version.Node.IsDeleted
                     && (captured.Contains(e.VersionId) || e.Version.State == ContentVersionState.Published))
            .ToListAsync(ct);
        return candidates
            .GroupBy(e => e.Version.NodeId)
            .ToDictionary(g => g.Key, g => g.FirstOrDefault(e => captured.Contains(e.VersionId)) ?? g.First());
    }

    /// <summary>One row's overlay (null stays null).</summary>
    private async Task<T?> OverlayInvariantsAsync(T? row, CancellationToken ct)
        => await OverlayInvariantsAsync(row, _readContext.Mode, _readContext.Snapshot, ct);

    private async Task<T?> OverlayInvariantsAsync(
        T? row, ContentReadMode mode, ContentReadSnapshot? snapshot, CancellationToken ct)
        => row == null ? null : (await OverlayInvariantsAsync([row], mode, snapshot, ct))[0];

    private static bool IsDefaultVariant(ContentVersion version)
        => version.Culture.Length == 0 && version.Segment.Length == 0;

    /// <summary>
    /// Replaces a translation's invariant relation rows with the default version's, so a move (or a page layout
    /// change) made in the default language is what every variant reads: every containment except the zone
    /// placement (<see cref="ZoneRelations.Zone"/>, which varies per variant), plus the type's registered
    /// <see cref="InvariantRelation"/>s.
    /// </summary>
    private void OverlayInvariantRelations(ContentVersion defaultVersion, ContentVersion variantVersion)
    {
        variantVersion.Relations.RemoveAll(IsInvariantRelation);
        variantVersion.Relations.AddRange(defaultVersion.Relations.Where(IsInvariantRelation));
    }

    private bool IsInvariantRelation(ContentRelation relation)
        => (relation.Kind == RelationKind.Containment && relation.Name != ZoneRelations.Zone)
        || IsInvariantRelation(relation.Name);

    public Task<HashSet<Guid>> GetPublishedNodeIdsAsync(CancellationToken ct = default)
        => _set.AsNoTracking()
               .Published(Variant)
               .Select(e => e.Version.NodeId)
               .Distinct()
               .ToHashSetAsync(ct);

    // ─── writes ───────────────────────────────────────────────────────────────

    public async Task<ContentWriteResult> SaveDraftAsync(T entity, int? expectedVersionNumber, CancellationToken ct = default)
    {
        if (entity == null) throw new ArgumentNullException(nameof(entity));
        if (ContentSegments.Normalize(Variant.Segment) is null)
            return new ContentWriteResult(false, ContentSegments.TooLongMessage);

        var nodeId = entity.Version.Node?.Id ?? Guid.Empty;
        using var _ = EnsureScope(ChangeSetKind.Save, nodeId == Guid.Empty ? null : nodeId);

        var (result, startedVariant) = nodeId == Guid.Empty
            ? (await CreateDraftAsync(entity, ct), false)
            : await EditDraftAsync(entity, nodeId, expectedVersionNumber, ct);
        if (result.Success)
            await RecordAsync(result.NodeId, result.VersionId,
                nodeId == Guid.Empty || startedVariant ? ContentChangeKind.Created : ContentChangeKind.Edited, ct);
        return result;
    }

    public async Task<ContentWriteResult> PublishAsync(Guid nodeId, CancellationToken ct = default)
    {
        var now = DateTime.UtcNow;
        using var _ = EnsureScope(ChangeSetKind.Publish, nodeId);

        var currentDraft = await FindCurrentDraftAsync(nodeId, ct);
        if (currentDraft == null)
            return new ContentWriteResult(false, NotFoundMessage);

        if (currentDraft.State == ContentVersionState.Published)
            return Written(currentDraft, nodeId, Variant);

        // A direct caller (e.g. a page's publish) gets the refusal; a write handler answers a deferred one itself.
        if (await _hooks.CheckPublishAsync(currentDraft, ct) is { } refusal)
            return new ContentWriteResult(false, refusal.Message);

        var otherPublished = await _versions
            .InVariant(Variant)
            .Where(v => v.NodeId == nodeId
                     && v.State == ContentVersionState.Published
                     && v.Id != currentDraft.Id)
            .ToListAsync(ct);

        // Archive prior published versions in their own SaveChanges so the promotion below never
        // transiently coexists with another Published row — the filtered unique index
        // UX_ContentVersion_PublishedVariant is checked per-statement, and EF Core does not
        // guarantee the order of UPDATEs within a single SaveChanges. Both saves run in one
        // transaction (joining the caller's when one is open; Npgsql has none nested), so a failure
        // between them never leaves the node with nothing live.
        var ambient = _context.Database.CurrentTransaction != null;
        await using var transaction = ambient ? null : await _context.Database.BeginTransactionAsync(ct);
        try
        {
            if (otherPublished.Count > 0)
            {
                foreach (var v in otherPublished)
                    v.State = ContentVersionState.Archived;
                await SaveChangesAsync(ct);
            }

            currentDraft.State = ContentVersionState.Published;
            currentDraft.PublishedBy = _userContext.CurrentUserId;
            currentDraft.PublishedUtc = now;
            currentDraft.ChangeSetId = _changeSetScope.Current;

            await SaveChangesAsync(ct);

            if (!ambient)
                await transaction!.CommitAsync(ct);
        }
        catch (DbUpdateException)
        {
            // The scoped context is shared, so the abandoned state flips are detached before the next
            // SaveChanges would replay them (the rollback restores only the rows).
            if (!ambient)
                await transaction!.RollbackAsync(CancellationToken.None);
            _context.Entry(currentDraft).State = EntityState.Detached;
            foreach (var v in otherPublished)
                _context.Entry(v).State = EntityState.Detached;
            return new ContentWriteResult(false, StaleVersionMessage);
        }

        await RecordAsync(nodeId, currentDraft.Id, ContentChangeKind.Published, ct);

        // Report the version this publish archived (at most one Published per variant), so a caller
        // whose follow-up step fails can hand it to RevertPublishAsync.
        return Written(currentDraft, nodeId, Variant) with { DisplacedVersionId = otherPublished.Select(v => v.Id).FirstOrDefault() };
    }

    /// <summary>Only a draft can be sent for approval.</summary>
    public const string NotSubmittableMessage = "Only a draft can be submitted for approval.";

    /// <summary>Only a draft or a draft in review can be approved.</summary>
    public const string NotApprovableMessage = "Only a draft or a draft in review can be approved.";

    /// <summary>Only a draft in review or approved can be sent back.</summary>
    public const string NotRejectableMessage = "Only a draft in review or an approved draft can be rejected.";

    public async Task<ContentWriteResult> ReviewAsync(Guid nodeId, ContentLifecycleAction action, string? reason = null, CancellationToken ct = default)
    {
        var (from, to, kind, refusal) = action switch
        {
            ContentLifecycleAction.Submit => (new[] { ContentVersionState.Draft }, ContentVersionState.InReview, ContentChangeKind.Submitted, NotSubmittableMessage),
            ContentLifecycleAction.Approve => ([ContentVersionState.Draft, ContentVersionState.InReview], ContentVersionState.Approved, ContentChangeKind.Approved, NotApprovableMessage),
            ContentLifecycleAction.Reject => ([ContentVersionState.InReview, ContentVersionState.Approved], ContentVersionState.Draft, ContentChangeKind.Rejected, NotRejectableMessage),
            _ => throw new ArgumentOutOfRangeException(nameof(action), action, "Not a review action."),
        };
        using var _ = EnsureScope(ChangeSetKind.Save, nodeId);

        // The state of the current draft changes in place, as a publish's does: the content stays the version it was.
        var currentDraft = await FindCurrentDraftAsync(nodeId, ct);
        if (currentDraft == null)
            return new ContentWriteResult(false, NotFoundMessage);
        if (!from.Contains(currentDraft.State))
            return new ContentWriteResult(false, refusal);

        currentDraft.State = to;
        if (action == ContentLifecycleAction.Reject && !string.IsNullOrWhiteSpace(reason))
        {
            var note = $"Rejected: {reason.Trim()}";
            if (!string.IsNullOrWhiteSpace(currentDraft.ChangeNote))
                note = $"{currentDraft.ChangeNote} — {note}";
            currentDraft.ChangeNote = note;
        }
        currentDraft.ChangeSetId = _changeSetScope.Current;
        await SaveChangesAsync(ct);
        await RecordAsync(nodeId, currentDraft.Id, kind, ct);
        return Written(currentDraft, nodeId, Variant);
    }

    public async Task<ContentWriteResult> UnpublishAsync(Guid nodeId, CancellationToken ct = default)
    {
        using var _ = EnsureScope(ChangeSetKind.Unpublish, nodeId);

        // Every branch below writes in a single SaveChanges, so an unpublish is atomic on its own.
        var currentDraft = await FindCurrentDraftAsync(nodeId, ct);
        if (currentDraft == null)
            return new ContentWriteResult(false, NotFoundMessage);

        if (ContentVersionStates.IsPending(currentDraft.State))
        {
            var published = await _versions
                .InVariant(Variant)
                .Where(v => v.NodeId == nodeId && v.State == ContentVersionState.Published)
                .ToListAsync(ct);
            foreach (var v in published)
                v.State = ContentVersionState.Archived;
            await SaveChangesAsync(ct);
            if (published.Count > 0)
                await RecordAsync(nodeId, currentDraft.Id, ContentChangeKind.Unpublished, ct);
            return Written(currentDraft, nodeId, Variant);
        }

        if (currentDraft.State == ContentVersionState.Published)
        {
            currentDraft.State = ContentVersionState.Draft;
            currentDraft.ChangeSetId = _changeSetScope.Current;
            await SaveChangesAsync(ct);
            await RecordAsync(nodeId, currentDraft.Id, ContentChangeKind.Unpublished, ct);
            return Written(currentDraft, nodeId, Variant);
        }

        return Written(currentDraft, nodeId, Variant);
    }

    /// <summary>
    /// Rolls a failed publish attempt back to the pre-publish state, undoing only what that publish
    /// changed: <paramref name="publishedVersionId"/> (the publish result's <c>VersionId</c>) returns to
    /// Draft, and <paramref name="displacedVersionId"/> (its <c>DisplacedVersionId</c>; empty when the
    /// publish archived nothing) is restored to Published. Unlike <see cref="UnpublishAsync"/>, this
    /// never takes down a version that was live before the attempt, and never brings back one that
    /// was not. A version that is no longer in the state the publish left it in is left alone.
    /// </summary>
    public async Task<ContentWriteResult> RevertPublishAsync(Guid nodeId, Guid publishedVersionId, Guid displacedVersionId, CancellationToken ct = default)
    {
        using var _ = EnsureScope(ChangeSetKind.Unpublish, nodeId);

        var published = await _versions
            .FirstOrDefaultAsync(v => v.Id == publishedVersionId && v.NodeId == nodeId, ct);
        if (published == null)
            return new ContentWriteResult(false, NotFoundMessage);

        if (published.State != ContentVersionState.Published)
            return new ContentWriteResult(true, VersionId: published.Id);

        var displaced = displacedVersionId == Guid.Empty
            ? null
            : await _versions.FirstOrDefaultAsync(v => v.Id == displacedVersionId
                                                    && v.NodeId == nodeId
                                                    && v.State == ContentVersionState.Archived, ct);

        // Demote in its own SaveChanges before promoting, so the filtered unique index
        // UX_ContentVersion_PublishedVariant never sees two Published rows (EF Core does not order
        // UPDATEs within one SaveChanges). One transaction keeps a failed promotion from leaving
        // the node with nothing live. A caller's open transaction (a user's gated action) owns the commit instead.
        var ambient = _context.Database.CurrentTransaction != null;
        await using var transaction = ambient ? null : await _context.Database.BeginTransactionAsync(ct);
        try
        {
            // The publish did not happen: a version that is still waiting on its schedule stays eligible
            // (ContentScheduleQueries publishes only a never-published version).
            published.State = ContentVersionState.Draft;
            published.PublishedUtc = null;
            published.PublishedBy = null;
            published.ChangeSetId = _changeSetScope.Current;
            await SaveChangesAsync(ct);

            if (displaced != null)
            {
                displaced.State = ContentVersionState.Published;
                await SaveChangesAsync(ct);
            }

            if (transaction != null)
                await transaction.CommitAsync(ct);
        }
        catch (DbUpdateException)
        {
            if (transaction != null)
                await transaction.RollbackAsync(ct);
            // The rollback restores the rows but not the change tracker; the context is scoped and
            // shared, so the abandoned state flips are detached before the next SaveChanges replays them.
            _context.Entry(published).State = EntityState.Detached;
            if (displaced != null)
                _context.Entry(displaced).State = EntityState.Detached;
            return new ContentWriteResult(false, StaleVersionMessage);
        }

        await RecordAsync(nodeId, published.Id, ContentChangeKind.PublishReverted, ct);
        return new ContentWriteResult(true, VersionId: displaced?.Id ?? published.Id);
    }

    public async Task<ContentWriteResult> RestoreAsync(Guid versionId, CancellationToken ct = default)
    {
        var now = DateTime.UtcNow;

        var historical = await _set
            .Include(e => e.Version)
            .FirstOrDefaultAsync(e => e.VersionId == versionId, ct);
        // A version in the recycle bin comes back only with its item or translation.
        if (historical == null || IsInBin(historical.Version))
            return new ContentWriteResult(false, "Version not found.");

        var nodeId = historical.Version.NodeId;
        var variant = new ContentVariant(historical.Version.Culture, historical.Version.Segment);
        using var _ = EnsureScope(ChangeSetKind.Restore, nodeId);

        var currentDraft = await TrackedCurrentDraftAsync(nodeId, variant, ct);

        if (currentDraft != null && currentDraft.VersionId == versionId)
            return Written(currentDraft.Version, nodeId, variant);

        var maxNumber = await MaxVersionNumberAsync(nodeId, variant, ct);
        var newNumber = maxNumber + 1;

        // A restore brings back exactly the historical relations (a loaded version has no pending writes).
        var newVersion = BuildVersion(
            historical.Version, historical.Version.Relations, nodeId, newNumber,
            ContentVersionState.Draft, isCurrentDraft: true, now,
            defaultNote: $"Restored from version {historical.Version.VersionNumber}", variant);

        // Clone the historical type-table row at the DTO level by detaching it and re-inserting
        // with a new key — no round-trip through a ViewModel, so every DTO field survives. Its relation
        // rows are detached too, so EF never tries to re-parent them onto the new version.
        _context.Entry(historical).State = EntityState.Detached;
        foreach (var relation in historical.Version.Relations)
            _context.Entry(relation).State = EntityState.Detached;
        _context.Entry(historical.Version).State = EntityState.Detached;

        historical.VersionId = newVersion.Id;
        historical.Version = newVersion;

        // Demote, then insert, in two saves inside one transaction (joining the caller's when one is open):
        // see EditDraftAsync for why one combined save trips UX_ContentVersion_DraftVariant.
        var oldVersion = currentDraft?.Version;
        var ambient = _context.Database.CurrentTransaction != null;
        await using var transaction = ambient ? null : await _context.Database.BeginTransactionAsync(ct);
        try
        {
            if (oldVersion != null)
            {
                oldVersion.IsCurrentDraft = false;
                await SaveChangesAsync(ct);
            }

            _set.Add(historical);
            await SaveChangesAsync(ct);

            if (!ambient)
                await transaction!.CommitAsync(ct);
        }
        catch (Exception ex)
        {
            // The scoped context is shared, so the abandoned demotion and insert are detached before the
            // next SaveChanges would replay them (the rollback restores only the rows).
            if (!ambient)
                await transaction!.RollbackAsync(CancellationToken.None);
            _context.Entry(historical).State = EntityState.Detached;
            _context.Entry(newVersion).State = EntityState.Detached;
            if (currentDraft != null)
                _context.Entry(currentDraft).State = EntityState.Detached;
            if (oldVersion != null)
                _context.Entry(oldVersion).State = EntityState.Detached;
            if (ex is DbUpdateException)
                return new ContentWriteResult(false, StaleVersionMessage);
            throw;
        }

        await RecordAsync(nodeId, newVersion.Id, ContentChangeKind.Restored, variant, ct);
        return Written(newVersion, nodeId, variant);
    }

    /// <summary>The change note of a draft a recycle bin restore brings back.</summary>
    public const string RestoredFromBinNote = "Restored from the recycle bin";

    public async Task<bool> WriteRestoredDraftAsync(RestoredDraft draft, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(draft);
        var source = await _set.Include(e => e.Version)
            .FirstOrDefaultAsync(e => e.VersionId == draft.SourceVersionId, ct);
        if (source == null)
            return false;

        var nodeId = source.Version.NodeId;
        var variant = new ContentVariant(source.Version.Culture, source.Version.Segment);
        using var _ = EnsureScope(ChangeSetKind.Restore, nodeId);

        var baseline = draft.Parent == null
            ? source.Version.Relations.ToList()
            : Reparent(source.Version.Relations, draft.Parent.NodeId);
        var newVersion = BuildVersion(
            source.Version, baseline, nodeId, await MaxVersionNumberAsync(nodeId, variant, ct) + 1,
            ContentVersionState.Draft, isCurrentDraft: true, DateTime.UtcNow, defaultNote: RestoredFromBinNote, variant);
        if (draft.Slug != null)
            newVersion.Slug = draft.Slug;

        _context.Entry(source).State = EntityState.Detached;
        foreach (var relation in source.Version.Relations)
            _context.Entry(relation).State = EntityState.Detached;
        _context.Entry(source.Version).State = EntityState.Detached;
        source.VersionId = newVersion.Id;
        source.Version = newVersion;

        // Nothing comes back live: the published version is archived (its routes went with the delete). The variant's
        // versions in this entry come out of it; those of a translation deleted on its own stay in their entry.
        var versions = await _versions.InVariant(variant)
            .Where(v => v.NodeId == nodeId && (v.RecycleBinEntryId == null || v.RecycleBinEntryId == draft.EntryId))
            .ToListAsync(ct);
        foreach (var version in versions)
        {
            version.RecycleBinEntryId = null;
            version.IsCurrentDraft = false;
            if (version.State == ContentVersionState.Published)
                version.State = ContentVersionState.Archived;
        }

        // Demote, then insert, in two saves (see EditDraftAsync for why one combined save trips the draft index).
        await SaveChangesAsync(ct);
        _set.Add(source);
        await SaveChangesAsync(ct);

        await RecordAsync(nodeId, newVersion.Id, ContentChangeKind.RestoredFromBin, variant, ct);
        return true;
    }

    public async Task<bool> PurgeVersionsAsync(Guid entryId, CancellationToken ct = default)
    {
        var rows = await _set.Include(e => e.Version).Where(e => e.Version.RecycleBinEntryId == entryId).ToListAsync(ct);
        if (rows.Count == 0)
            return true;

        await _hooks.VersionsDeletingAsync(rows.Select(r => r.VersionId).ToList(), ct);
        var versions = rows.Select(r => r.Version).ToList();
        _set.RemoveRange(rows);
        _versions.RemoveRange(versions);
        try
        {
            await SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            _context.ChangeTracker.Clear();
            return false;
        }
        return true;
    }

    /// <summary>The relations with the containment parent replaced by <paramref name="parentNodeId"/> (none: removed).</summary>
    private static List<ContentRelation> Reparent(IEnumerable<ContentRelation> relations, Guid? parentNodeId)
    {
        var result = new List<ContentRelation>();
        foreach (var relation in relations)
        {
            if (relation.Kind != RelationKind.Containment)
                result.Add(relation);
            else if (parentNodeId is { } parent)
                result.Add(relation with { TargetNodeId = parent });
        }
        return result;
    }

    /// <summary>
    /// Starts a variant: copies <paramref name="sourceVersionId"/> (any version of this node, default variant by
    /// convention) — or, when omitted, the default variant's current draft — into a new current draft in
    /// <paramref name="variant"/>. The caller then edits and publishes it through the ordinary paths. A variant that
    /// already has a current draft is returned unchanged.
    /// </summary>
    public Task<ContentWriteResult> CreateVariantAsync(
        Guid nodeId, ContentVariant variant, Guid? sourceVersionId = null, CancellationToken ct = default)
        => variant == ContentVariant.Default
            ? Task.FromResult(new ContentWriteResult(false, "The default variant is created by an ordinary save."))
            : _lifecycle.RunAsync(
                new ContentOperation(ContentLifecycleAction.CreateVariant, _contentTypeKey, nodeId, Variant: variant),
                c => CreateVariantCoreAsync(nodeId, variant, sourceVersionId, c),
                reason => new ContentWriteResult(false, reason), ct);

    private async Task<ContentWriteResult> CreateVariantCoreAsync(
        Guid nodeId, ContentVariant variant, Guid? sourceVersionId, CancellationToken ct)
    {
        if (ContentSegments.Normalize(variant.Segment) is null)
            return new ContentWriteResult(false, ContentSegments.TooLongMessage);

        using var _ = EnsureScope(ChangeSetKind.Save, nodeId);

        var existing = await _versions.InVariant(variant).FirstOrDefaultAsync(v => v.NodeId == nodeId && v.IsCurrentDraft, ct);
        if (existing != null)
            return Written(existing, nodeId, variant);

        var source = sourceVersionId is { } id
            ? await _set.Include(e => e.Version).FirstOrDefaultAsync(e => e.VersionId == id && e.Version.NodeId == nodeId, ct)
            : await _set.Include(e => e.Version).InVariant(ContentVariant.Default)
                  .FirstOrDefaultAsync(e => e.Version.NodeId == nodeId && e.Version.IsCurrentDraft, ct);
        if (source == null)
            return new ContentWriteResult(false, NotFoundMessage);

        var now = DateTime.UtcNow;
        // A translation in the recycle bin keeps its numbers: a new one starts after them.
        var hasVariantVersions = await _versions.InVariant(variant).AnyAsync(v => v.NodeId == nodeId, ct);
        var number = hasVariantVersions ? await MaxVersionNumberAsync(nodeId, variant, ct) + 1 : 0;
        var note = sourceVersionId is null
            ? VariantCreatedNote
            : $"{VariantCreatedNote} from version {source.Version.VersionNumber}";

        var newVersion = BuildVersion(
            source.Version, source.Version.Relations, nodeId, number,
            ContentVersionState.Draft, isCurrentDraft: true, now, defaultNote: note, variant);

        _context.Entry(source).State = EntityState.Detached;
        foreach (var relation in source.Version.Relations)
            _context.Entry(relation).State = EntityState.Detached;
        _context.Entry(source.Version).State = EntityState.Detached;

        source.VersionId = newVersion.Id;
        source.Version = newVersion;

        _set.Add(source);
        try
        {
            await SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            _context.Entry(source).State = EntityState.Detached;
            _context.Entry(newVersion).State = EntityState.Detached;
            return new ContentWriteResult(false, StaleVersionMessage);
        }

        await RecordAsync(nodeId, newVersion.Id, ContentChangeKind.Created, variant, ct);
        return Written(newVersion, nodeId, variant);
    }

    /// <summary>The default variant is kept; deleting it is always refused.</summary>
    public const string DefaultVariantDeleteMessage = "The default variant cannot be deleted.";

    /// <summary>The variant being deleted has no versions for the node.</summary>
    public const string VariantNotFoundMessage = "The variant does not exist.";

    /// <summary>The variant still has a published version (it must be unpublished first).</summary>
    public const string LiveVariantDeleteMessage = "The variant is live; a live variant must be unpublished first.";

    /// <summary>The variant delete failed at the store (e.g. a concurrent write).</summary>
    public const string VariantDeleteFailedMessage = "The variant could not be deleted.";

    /// <summary>
    /// Moves one variant to the recycle bin (the default variant cannot be deleted, and a live variant must be
    /// unpublished first): its versions are tagged with a new bin entry and lose the current-draft flag, so every read
    /// skips them and the variant can be started again. Deleting the node still deletes every variant.
    /// </summary>
    public Task<ContentWriteResult> DeleteVariantAsync(Guid nodeId, ContentVariant variant, CancellationToken ct = default)
        => variant == ContentVariant.Default
            ? Task.FromResult(new ContentWriteResult(false, DefaultVariantDeleteMessage))
            : _lifecycle.RunAsync(
                new ContentOperation(ContentLifecycleAction.DeleteVariant, _contentTypeKey, nodeId, Variant: variant),
                c => DeleteVariantCoreAsync(nodeId, variant, c),
                reason => new ContentWriteResult(false, reason), ct);

    private async Task<ContentWriteResult> DeleteVariantCoreAsync(Guid nodeId, ContentVariant variant, CancellationToken ct)
    {
        using var _ = EnsureScope(ChangeSetKind.Delete, nodeId);

        var versions = await _versions.InVariant(variant)
            .Where(v => v.NodeId == nodeId && v.RecycleBinEntryId == null)
            .ToListAsync(ct);
        if (versions.Count == 0)
            return new ContentWriteResult(false, VariantNotFoundMessage);
        if (versions.Any(v => v.State == ContentVersionState.Published))
            return new ContentWriteResult(false, LiveVariantDeleteMessage);

        var title = (versions.FirstOrDefault(v => v.IsCurrentDraft) ?? versions.MaxBy(v => v.VersionNumber)!).Title;
        var entry = new RecycleBinEntryDTO
        {
            Id = Guid.NewGuid(),
            SiteId = versions[0].Node.SiteId,
            NodeId = nodeId,
            ContentTypeKey = _contentTypeKey,
            Title = title.Length > RecycleBinStore.TitleMaxLength ? title[..RecycleBinStore.TitleMaxLength] : title,
            Culture = variant.Culture,
            Segment = variant.Segment,
            DeletedUtc = DateTime.UtcNow,
            DeletedBy = _changeSetScope.CurrentUserId,
        };
        _context.Set<RecycleBinEntryDTO>().Add(entry);
        foreach (var version in versions)
        {
            version.RecycleBinEntryId = entry.Id;
            version.IsCurrentDraft = false;
        }

        try
        {
            await SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            _context.ChangeTracker.Clear();
            return new ContentWriteResult(false, VariantDeleteFailedMessage);
        }

        await RecordAsync(nodeId, Guid.Empty, ContentChangeKind.Deleted, variant, ct);
        return new ContentWriteResult(true);
    }

    public async Task<bool> DeleteAsync(Guid nodeId, bool softDelete, CancellationToken ct = default)
    {
        using var _ = EnsureScope(ChangeSetKind.Delete, nodeId);

        var node = await _nodes.FirstOrDefaultAsync(n => n.Id == nodeId, ct);
        if (node == null)
            return false;

        if (softDelete)
        {
            node.IsDeleted = true;
            await SaveChangesAsync(ct);
            await RecordAsync(nodeId, Guid.Empty, ContentChangeKind.Deleted, ct);
            return true;
        }

        var typeRows = await _set.Where(e => e.Version.NodeId == nodeId).ToListAsync(ct);
        var versionRows = await _versions.Where(v => v.NodeId == nodeId).ToListAsync(ct);

        // What refers to these versions goes with them (e.g. the page history entries that captured them).
        await _hooks.VersionsDeletingAsync(versionRows.Select(v => v.Id).ToList(), ct);

        _set.RemoveRange(typeRows);
        _versions.RemoveRange(versionRows);
        // Its translations deleted earlier have bin entries of their own, which now hold nothing.
        _context.Set<RecycleBinEntryDTO>().RemoveRange(
            await _context.Set<RecycleBinEntryDTO>().Where(e => e.NodeId == nodeId && e.Culture != null).ToListAsync(ct));
        _nodes.Remove(node);

        try
        {
            await SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            // A change handler may have inserted a row referencing one of these versions between the
            // removal sweep and this save; refuse instead of letting the FK violation escape.
            _context.ChangeTracker.Clear();
            return false;
        }
        await RecordAsync(nodeId, Guid.Empty, ContentChangeKind.Deleted, ct);
        return true;
    }

    private static bool IsInBin(ContentVersion version) => version.RecycleBinEntryId != null || version.Node.IsDeleted;

    public async Task<bool> DeleteVersionAsync(Guid versionId, CancellationToken ct = default)
    {
        var entity = await _set
            .Include(e => e.Version)
            .FirstOrDefaultAsync(e => e.VersionId == versionId, ct);
        // A version in the recycle bin goes only with its item or translation: a restore needs it.
        if (entity == null || IsInBin(entity.Version))
            return false;
        // Read now: EF may clear the entity's reference to its version when the save deletes both.
        var nodeId = entity.Version.NodeId;

        // A published version is what is live; deleting it would silently unpublish content while
        // route projections keep resolving. Unpublish first, then the version is an ordinary
        // historical Archived row.
        if (entity.Version.State == ContentVersionState.Published)
            return false;

        // Match the admin UI, which hides Delete on the latest version: never delete the
        // highest-numbered version (that also covers a node's single version for free). Scope the max
        // to the same variant the deleted version belongs to — a non-empty culture/segment otherwise
        // collapses the aggregate to 0 and makes every version permanently undeletable.
        var culture = entity.Version.Culture;
        var segment = entity.Version.Segment;
        var maxVersion = await _set
            .Where(e => e.Version.NodeId == nodeId
                     && e.Version.Culture == culture
                     && e.Version.Segment == segment)
            .MaxAsync(e => (int?)e.Version.VersionNumber, ct) ?? 0;

        if (entity.Version.VersionNumber >= maxVersion)
            return false;

        // A user's delete of a version something still refers to is refused upstream (the write handlers ask
        // the hooks first); reaching here means an internal cleanup such as a zone delete.
        await _hooks.VersionsDeletingAsync([versionId], ct);

        _set.Remove(entity);
        _versions.Remove(entity.Version);
        try
        {
            await SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            // A change handler may have inserted a row referencing this version between the removal sweep
            // and this save; refuse instead of letting the FK violation escape.
            _context.ChangeTracker.Clear();
            return false;
        }
        await RecordAsync(nodeId, versionId, ContentChangeKind.VersionDeleted, ct);
        return true;
    }

    // ─── helpers ──────────────────────────────────────────────────────────────

    public async Task<ContentWriteResult> CreateWithNodeIdAsync(T entity, Guid nodeId, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(entity);
        if (nodeId == Guid.Empty) throw new ArgumentException("A node id is required.", nameof(nodeId));

        using var _ = EnsureScope(ChangeSetKind.Save, nodeId);
        // Node ids are global (one key across every site), so the check looks past the site filter.
        if (await _nodes.IgnoreQueryFilters(CmsQueryFilters.SiteOnly).AnyAsync(n => n.Id == nodeId, ct))
            return new ContentWriteResult(false, AlreadyExistsMessage);

        ContentWriteResult created;
        try
        {
            created = await CreateDraftAsync(entity, ct, nodeId);
        }
        // A concurrent create of the same node: Postgres reports the primary key (DbUpdateException); the
        // InMemory provider throws from its store or the change tracker instead.
        catch (Exception ex) when (ex is DbUpdateException or ArgumentException or InvalidOperationException)
        {
            _context.Entry(entity).State = EntityState.Detached;
            _context.Entry(entity.Version).State = EntityState.Detached;
            if (entity.Version.Node != null)
                _context.Entry(entity.Version.Node).State = EntityState.Detached;
            return new ContentWriteResult(false, AlreadyExistsMessage);
        }

        await RecordAsync(nodeId, created.VersionId, ContentChangeKind.Created, ct);
        return created;
    }

    private async Task<ContentWriteResult> CreateDraftAsync(T entity, CancellationToken ct, Guid? nodeId = null)
    {
        var now = DateTime.UtcNow;
        var siteId = _context.SiteIdForNewRow(entity.Version.Node?.SiteId, _contentTypeScope);
        var node = new ContentNode
        {
            Id = nodeId ?? Guid.NewGuid(),
            ContentTypeKey = _contentTypeKey,
            SiteId = siteId,
            IsHidden = entity.Version.Node?.IsHidden ?? false,
            IsArchived = entity.Version.Node?.IsArchived ?? false,
            IsDeleted = entity.Version.Node?.IsDeleted ?? false,
            CreatedUtc = now,
            CreatedBy = _userContext.CurrentUserId
        };

        var version = BuildVersion(entity.Version, [], node.Id, 0, ContentVersionState.Draft, isCurrentDraft: true, now, defaultNote: "Created", Variant);
        if (await ValidateContainmentAsync(version, siteId, ct) is { } containmentError)
            return new ContentWriteResult(false, containmentError);
        version.Node = node;

        entity.Version = version;
        entity.VersionId = version.Id;

        _set.Add(entity);
        await SaveChangesAsync(ct);
        return Written(version, node.Id, Variant);
    }

    /// <remarks>
    /// The first save of a non-default variant (a translation, a segment copy) that has no current draft yet starts
    /// it here from a baseline: the current draft of the variant <paramref name="entity"/>'s version was read in, when
    /// that variant is a non-default one the write variant falls back to (<see cref="ContentVariantFallback"/>: the
    /// zone editor edits the fallback it shows, e.g. <c>fr</c> in <c>fr-ca</c>), else the first fallback that has a
    /// current draft (a form maps a fresh entity, which names no variant; the edit form started from that same draft). Its relations carry forward, the posted <paramref name="expectedVersionNumber"/> is checked against it
    /// (that is what the form or zone editor showed), and the new version is the variant's first. The baseline's draft
    /// is left untouched. Doing it inside the save means a save that fails never leaves a half-started variant behind.
    /// </remarks>
    private async Task<(ContentWriteResult Result, bool StartedVariant)> EditDraftAsync(
        T entity, Guid nodeId, int? expectedVersionNumber, CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        var currentDraft = await TrackedCurrentDraftAsync(nodeId, Variant, ct);
        var startsVariant = false;
        if (currentDraft == null && Variant != ContentVariant.Default)
        {
            currentDraft = await TrackedBaselineDraftAsync(nodeId, entity.Version, ct);
            startsVariant = currentDraft != null;
        }

        if (currentDraft == null)
            return (new ContentWriteResult(false, NotFoundMessage), false);

        // A variant's first save is checked against nothing: the baseline is another variant's draft, and a change
        // there must not refuse a translation. A form that starts one expects NotStartedVersionNumber, which a
        // variant draft created meanwhile (by another tab) never matches.
        if (!startsVariant && expectedVersionNumber.HasValue && currentDraft.Version.VersionNumber != expectedVersionNumber.Value)
            return (new ContentWriteResult(false, StaleVersionMessage), false);

        // Every save is history: versions are never rewritten in place, so each save mints a new current
        // draft and the previous one (published or not) stays restorable. A variant's numbers count on from its
        // own history (a variant deleted earlier leaves none, so it starts again at 0).
        var number = startsVariant
            ? await NextVariantVersionNumberAsync(nodeId, Variant, ct)
            : await MaxVersionNumberAsync(nodeId, Variant, ct) + 1;

        await KeepUninstalledTargetsAsync(entity.Version, currentDraft.Version.Relations, ct);

        // The current draft's relations carry forward; only the names the caller wrote change.
        var newVersion = BuildVersion(entity.Version, currentDraft.Version.Relations, nodeId, number,
            ContentVersionState.Draft, isCurrentDraft: true, now,
            defaultNote: startsVariant ? VariantCreatedNote : "Edited", Variant);
        if (await ValidateContainmentAsync(newVersion, currentDraft.Version.Node.SiteId, ct) is { } containmentError)
            return (new ContentWriteResult(false, containmentError), false);

        // A caller may hand back an instance the context already tracks (identity resolution can even
        // make it the same instance as currentDraft). It is re-keyed as a new row, so it must be
        // detached first (EF never lets a tracked key change) — before any save, so edits the caller
        // made to the tracked instance are never flushed onto the old version's row. The ContentVersion
        // and ContentNode rows are tracked separately, so the demotion below persists regardless.
        if (_context.Entry(entity).State != EntityState.Detached)
            _context.Entry(entity).State = EntityState.Detached;

        // The demotion of the old draft and the promotion of the new one are separate SaveChanges calls
        // inside one transaction: the filtered unique index UX_ContentVersion_DraftVariant is checked
        // per-statement and EF Core does not order INSERTs before UPDATEs within one SaveChanges, so a
        // combined save would transiently hold two current drafts and fail spuriously. When a caller
        // already opened a transaction (no nested transactions on Npgsql), the two saves join it as-is.
        // Captured before the swap below: when entity is currentDraft, currentDraft.Version becomes newVersion.
        var oldVersion = currentDraft.Version;
        var ambient = _context.Database.CurrentTransaction != null;
        await using var transaction = ambient ? null : await _context.Database.BeginTransactionAsync(ct);
        try
        {
            // A variant's first version demotes nothing: the baseline is another variant's current draft, which
            // stays that variant's.
            if (!startsVariant)
                oldVersion.IsCurrentDraft = false;
            ApplyNodeFields(oldVersion.Node, entity.Version.Node);
            await SaveChangesAsync(ct);

            entity.Version = newVersion;
            entity.VersionId = newVersion.Id;
            _set.Add(entity);
            await SaveChangesAsync(ct);

            if (!ambient)
                await transaction!.CommitAsync(ct);
        }
        catch (DbUpdateException)
        {
            // The scoped context is shared, so the abandoned demotion and insert are detached before the
            // next SaveChanges would replay them (the transaction's rollback restores only the rows).
            if (!ambient)
                await transaction!.RollbackAsync(CancellationToken.None);
            _context.Entry(entity).State = EntityState.Detached;
            _context.Entry(newVersion).State = EntityState.Detached;
            _context.Entry(currentDraft).State = EntityState.Detached;
            _context.Entry(oldVersion).State = EntityState.Detached;
            return (new ContentWriteResult(false, StaleVersionMessage), false);
        }
        catch
        {
            if (!ambient)
                await transaction!.RollbackAsync(CancellationToken.None);
            _context.Entry(entity).State = EntityState.Detached;
            _context.Entry(newVersion).State = EntityState.Detached;
            _context.Entry(currentDraft).State = EntityState.Detached;
            _context.Entry(oldVersion).State = EntityState.Detached;
            throw;
        }

        return (Written(newVersion, nodeId, Variant), startsVariant);
    }

    /// <summary>
    /// Refuses a containment from a tenant-scoped source (null site) to a site-owned target. A site item may link
    /// to a tenant item, but a tenant item belongs to every site and cannot sit under one site's parent.
    /// </summary>
    private async Task<string?> ValidateContainmentAsync(ContentVersion version, Guid? sourceSite, CancellationToken ct)
    {
        if (sourceSite != null || !_context.SiteFilterEnabled)
            return null;

        var targets = version.Relations
            .Where(r => r.Kind == RelationKind.Containment)
            .Select(r => r.TargetNodeId)
            .Distinct()
            .ToList();
        if (targets.Count == 0)
            return null;

        var underSite = await _nodes.IgnoreQueryFilters([CmsQueryFilters.Site]).AsNoTracking()
            .AnyAsync(n => targets.Contains(n.Id) && n.SiteId != null, ct);
        return underSite ? TenantContainmentMessage : null;
    }

    /// <summary>
    /// Drops the pending writes that would clear a relation whose target is of a content type this host does not
    /// install. The form shows no field for it, so the empty value is not somebody's choice; the rows carry forward.
    /// </summary>
    private async Task KeepUninstalledTargetsAsync(
        ContentVersion version, IReadOnlyCollection<ContentRelation> stored, CancellationToken ct)
    {
        if (_contentTypes == null)
            return;

        var cleared = stored.Where(r => version.RelationWrites.TryGetValue(r.Name, out var values) && values.Count == 0).ToList();
        if (cleared.Count == 0)
            return;

        var targetIds = cleared.Select(r => r.TargetNodeId).Distinct().ToList();
        var types = await _nodes.IgnoreQueryFilters([CmsQueryFilters.Site]).AsNoTracking()
            .Where(n => targetIds.Contains(n.Id))
            .Select(n => new { n.Id, n.ContentTypeKey })
            .ToDictionaryAsync(n => n.Id, n => n.ContentTypeKey, ct);
        var kept = cleared
            .Where(r => types.TryGetValue(r.TargetNodeId, out var type) && _contentTypes.Get(type) == null)
            .Select(r => r.Name)
            .ToHashSet(StringComparer.Ordinal);
        if (kept.Count > 0)
            version.RelationWrites = version.RelationWrites.Where(w => !kept.Contains(w.Key)).ToDictionary(w => w.Key, w => w.Value);
    }

    /// <summary>
    /// A new version row carrying <paramref name="source"/>'s fields. Its change note is the ambient one
    /// (<see cref="IChangeSetScope.UseChangeNote"/>), else <paramref name="defaultNote"/> — never the
    /// source's, so a note describes only the save that wrote it. Its relations are
    /// <paramref name="baseline"/>'s, with the names in <paramref name="source"/>'s
    /// <see cref="ContentVersion.RelationWrites"/> replaced by what was written.
    /// </summary>
    private ContentVersion BuildVersion(
        ContentVersion source,
        IReadOnlyCollection<ContentRelation> baseline,
        Guid nodeId,
        int versionNumber,
        ContentVersionState state,
        bool isCurrentDraft,
        DateTime now,
        string defaultNote,
        ContentVariant variant)
    {
        var id = Guid.NewGuid();
        return new()
        {
            Id = id,
            NodeId = nodeId,
            VersionNumber = versionNumber,
            Culture = variant.Culture,
            Segment = variant.Segment,
            State = state,
            IsCurrentDraft = isCurrentDraft,
            Title = source.Title ?? string.Empty,
            Slug = NormalizeSlug(source.Title, source.Slug),
            CreatedBy = _userContext.CurrentUserId,
            CreatedUtc = now,
            PublishStartUtc = source.PublishStartUtc,
            PublishEndUtc = source.PublishEndUtc,
            ChangeNote = string.IsNullOrEmpty(_changeSetScope.CurrentChangeNote) ? defaultNote : _changeSetScope.CurrentChangeNote,
            ChangeSetId = _changeSetScope.Current,
            CustomFields = source.CustomFields.Select(c => c with { }).ToList(),
            Relations = ContentVersionRelations.Overlay(baseline, source.RelationWrites, id)
        };
    }

    private Task<ContentVersion?> FindCurrentDraftAsync(Guid nodeId, CancellationToken ct)
        => _versions.InVariant(Variant).FirstOrDefaultAsync(v => v.NodeId == nodeId && v.IsCurrentDraft, ct);

    /// <summary>
    /// The tracked draft a write variant's first version starts from: the current draft of <paramref name="read"/>'s
    /// variant when that is a non-default variant the write variant falls back to (the zone editor saves the entity it
    /// read there), else the current draft of the first fallback that has one (<c>fr-ca</c> → <c>fr</c> → default:
    /// what the admin's edit form and Start-from picker showed for an entity mapped fresh, with no variant). Null
    /// when no fallback has a current draft.
    /// </summary>
    private async Task<T?> TrackedBaselineDraftAsync(Guid nodeId, ContentVersion read, CancellationToken ct)
    {
        var fallbacks = ContentVariantFallback.After(Variant, _context.SiteCultures);
        var source = new ContentVariant(read.Culture, read.Segment);
        if (source != ContentVariant.Default && fallbacks.Contains(source))
            return await TrackedCurrentDraftAsync(nodeId, source, ct);

        foreach (var fallback in fallbacks)
        {
            if (await TrackedCurrentDraftAsync(nodeId, fallback, ct) is { } draft)
                return draft;
        }
        return null;
    }

    /// <summary>A variant's current draft of <paramref name="nodeId"/>, tracked, with its version (deleted nodes included).</summary>

    private Task<T?> TrackedCurrentDraftAsync(Guid nodeId, ContentVariant variant, CancellationToken ct)
        => _set.Include(e => e.Version)
               .InVariant(variant)
               .FirstOrDefaultAsync(e => e.Version.NodeId == nodeId && e.Version.IsCurrentDraft, ct);

    /// <summary>The highest version number of <paramref name="nodeId"/>'s variant (0 for none).</summary>
    private async Task<int> MaxVersionNumberAsync(Guid nodeId, ContentVariant variant, CancellationToken ct)
        => await _set.InVariant(variant)
               .Where(e => e.Version.NodeId == nodeId)
               .MaxAsync(e => (int?)e.Version.VersionNumber, ct) ?? 0;

    /// <summary>The number a variant's next version gets: one past its highest, or 0 when it has none yet.</summary>
    private async Task<int> NextVariantVersionNumberAsync(Guid nodeId, ContentVariant variant, CancellationToken ct)
        => await _set.InVariant(variant)
               .Where(e => e.Version.NodeId == nodeId)
               .MaxAsync(e => (int?)e.Version.VersionNumber, ct) is { } max ? max + 1 : 0;

    /// <summary>A success that leaves <paramref name="current"/> as the variant's current draft, told to the open <see cref="SavedVersionScope"/>.</summary>
    private static ContentWriteResult Written(ContentVersion current, Guid nodeId, ContentVariant variant)
    {
        SavedVersionScope.Report(nodeId, variant, current.VersionNumber);
        return new ContentWriteResult(true, VersionId: current.Id, NodeId: nodeId);
    }

    /// <summary>Reports one successful write to the lifecycle gate, under the change set open now.</summary>
    private Task RecordAsync(Guid nodeId, Guid versionId, ContentChangeKind kind, CancellationToken ct)
        => RecordAsync(nodeId, versionId, kind, Variant, ct);

    /// <summary>
    /// Reports a write whose variant is not the ambient scope's (a restore, a variant create/delete), so the feed
    /// and the stale notices name the variant that actually changed.
    /// </summary>
    private Task RecordAsync(Guid nodeId, Guid versionId, ContentChangeKind kind, ContentVariant variant, CancellationToken ct)
        => _recorder?.RecordAsync(new ContentChange(nodeId, _contentTypeKey, versionId, _changeSetScope.Current, kind, variant), ct)
           ?? Task.CompletedTask;

    private IDisposable? EnsureScope(ChangeSetKind kind, Guid? rootNodeId)
        => _changeSetScope.Current == Guid.Empty
            ? _changeSetScope.Begin(kind, rootNodeId, null)
            : null;

    /// <summary>
    /// Carries a save's node-level edits onto the node. Only <see cref="ContentNode.IsHidden"/> is editable:
    /// <see cref="ContentNode.SiteId"/> and <see cref="ContentNode.IsArchived"/> are set when the node is created and
    /// never change on a save (view models do not carry them, so copying them would reset them). Moving a node to
    /// another site is a dedicated operation, not a save.
    /// </summary>
    private static void ApplyNodeFields(ContentNode target, ContentNode source)
        => target.IsHidden = source.IsHidden;

    private static string NormalizeSlug(string? title, string slug)
        => Slugs.SlugNormalizer.Normalize(string.IsNullOrWhiteSpace(slug) ? title : slug);

    protected virtual Task<int> SaveChangesAsync(CancellationToken ct)
        => _context.SaveChangesAsync(ct);
}
