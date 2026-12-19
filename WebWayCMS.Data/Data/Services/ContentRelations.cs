using Microsoft.EntityFrameworkCore;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Caching;
using WebWayCMS.Data.Services.ContentTypes;
using WebWayCMS.Data.Services.Variants;

namespace WebWayCMS.Data.Services;

/// <inheritdoc cref="IContentRelations"/>
public sealed class ContentRelations : IContentRelations
{
    private readonly CmsDbContext _context;
    private readonly IContentReadContext? _readContext;
    private readonly IContentReadCache? _readCache;
    private readonly IContentVariantScope _variantScope;
    private readonly InvariantFieldMap _invariants;
    private readonly IContentTypeRegistry? _contentTypes;

    /// <param name="context">The CMS database.</param>
    /// <param name="readContext">
    /// Which versions <see cref="GetTargetsAtReadContextAsync"/> reads; the other queries are live-version
    /// queries and ignore it. Registered in both deployment modes.
    /// </param>
    /// <param name="readCache">Caches published-mode target reads; null when caching is disabled.</param>
    /// <param name="variantScope">The write variant the current-draft reads start their fallback chain from.</param>
    /// <param name="invariants">The registered <see cref="InvariantRelation"/>s a translation reads from the default.</param>
    /// <param name="contentTypes">Maps a node's content type key to its DTO type for <paramref name="invariants"/>.</param>
    public ContentRelations(
        CmsDbContext context,
        IContentReadContext? readContext = null,
        IContentReadCache? readCache = null,
        IContentVariantScope? variantScope = null,
        InvariantFieldMap? invariants = null,
        IContentTypeRegistry? contentTypes = null)
    {
        _context = context ?? throw new ArgumentNullException(nameof(context));
        _readContext = readContext;
        _readCache = readCache;
        _variantScope = variantScope ?? new ContentVariantScope();
        _invariants = invariants ?? InvariantFieldMap.Empty;
        _contentTypes = contentTypes;
    }

    /// <summary>The variant current-draft relation reads use (the write variant), else the default variant.</summary>
    private ContentVariant Variant => _variantScope.Current;

    public async Task<IReadOnlyList<RelationReferrer>> GetLiveReferrersAsync(
        Guid targetNodeId, RelationKind? kind = null, CancellationToken ct = default)
    {
        var rows = await LiveVersions()
            .SelectMany(v => v.Relations
                .Where(r => r.TargetNodeId == targetNodeId && (kind == null || r.Kind == kind))
                .Select(r => new
                {
                    v.NodeId,
                    v.Node.ContentTypeKey,
                    v.Title,
                    v.IsCurrentDraft,
                    Published = v.State == ContentVersionState.Published,
                    r.Name,
                    r.Kind
                }))
            .ToListAsync(ct);

        return rows
            .GroupBy(r => (r.NodeId, r.Name))
            .Select(g =>
            {
                // Name the source by its current draft's title when it has one there.
                var named = g.FirstOrDefault(r => r.IsCurrentDraft) ?? g.First();
                return new RelationReferrer(
                    g.Key.NodeId, named.ContentTypeKey, named.Title, g.Key.Name, named.Kind,
                    OnCurrentDraft: g.Any(r => r.IsCurrentDraft),
                    OnPublished: g.Any(r => r.Published));
            })
            .ToList();
    }

    public Task<IReadOnlyList<RelationReferrer>> GetLiveChildrenAsync(Guid parentNodeId, CancellationToken ct = default)
        => GetLiveReferrersAsync(parentNodeId, RelationKind.Containment, ct);

    public async Task<IReadOnlyList<Guid>> GetLiveOwnedTargetsAsync(Guid sourceNodeId, CancellationToken ct = default)
        => await LiveVersions()
            .Where(v => v.NodeId == sourceNodeId)
            .SelectMany(v => v.Relations.Where(r => r.Kind == RelationKind.Owned).Select(r => r.TargetNodeId))
            .Distinct()
            .ToListAsync(ct);

    public async Task<Guid?> GetCurrentDraftTargetAsync(Guid sourceNodeId, string name, CancellationToken ct = default)
        => (await CurrentDraftTargetsAsync(sourceNodeId, name, ct)).Select(t => (Guid?)t).FirstOrDefault();

    public async Task<IReadOnlyList<Guid>> GetCurrentDraftTargetsAsync(Guid sourceNodeId, string name, CancellationToken ct = default)
        => await CurrentDraftTargetsAsync(sourceNodeId, name, ct);

    /// <summary>
    /// The targets on the source's current draft in the first variant of the write variant's fallback chain that has
    /// one (<c>fr-ca</c> → <c>fr</c> → default, <see cref="ContentVariantFallback"/>): zones, and items or pages that
    /// are not translated, exist only in a fallback. A translation's default-owned rows come from the default draft.
    /// </summary>
    private async Task<List<Guid>> CurrentDraftTargetsAsync(Guid sourceNodeId, string name, CancellationToken ct)
    {
        foreach (var variant in ContentVariantFallback.ChainFor(Variant, _context.SiteCultures).Entries)
        {
            var source = await SourceVersionAsync(Versions().CurrentDrafts(variant), sourceNodeId, ct);
            if (source != null)
                return await TargetsAsync(source, name, ContentReadMode.Draft, null, ct);
        }
        return [];
    }

    public async Task<IReadOnlyList<Guid>> GetTargetsAtReadContextAsync(
        Guid sourceNodeId, string relationName, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(relationName);
        var ctx = _readContext
            ?? throw new InvalidOperationException("Reading relations at the read context needs an IContentReadContext.");

        // Published reads go through the read cache like every store read; never while a transaction is
        // open (it may see uncommitted writes, and must see its own).
        if (ctx.Mode == ContentReadMode.Published && _readCache != null && !_context.HasOpenTransaction)
        {
            var site = _context.CurrentSiteId is { } siteId ? $":{siteId}" : string.Empty;
            return await _readCache.GetOrCreateAsync(
                $"relations:{sourceNodeId}:{relationName}:{ctx.Variants.Key}{site}",
                async token => await LoadTargetsAsync(ctx, sourceNodeId, relationName, token),
                ct);
        }

        return await LoadTargetsAsync(ctx, sourceNodeId, relationName, ct);
    }

    private async Task<List<Guid>> LoadTargetsAsync(
        IContentReadContext ctx, Guid sourceNodeId, string relationName, CancellationToken ct)
    {
        var source = await SourceVersionAsync(Versions().AtReadContext(ctx), sourceNodeId, ct);
        return source == null ? [] : await TargetsAsync(source, relationName, ctx.Mode, ctx.Snapshot, ct);
    }

    /// <summary>The version a read selected for a source node, with what the overlay needs to know about it.</summary>
    private sealed record SourceVersion(Guid Id, Guid NodeId, string Culture, string Segment, string ContentTypeKey);

    /// <summary>One relation row of a version.</summary>
    private sealed record RelationRow(Guid TargetNodeId, int Ordinal, RelationKind Kind);

    private static Task<SourceVersion?> SourceVersionAsync(IQueryable<ContentVersion> versions, Guid nodeId, CancellationToken ct)
        => versions
            .Where(v => v.NodeId == nodeId)
            .Select(v => new SourceVersion(v.Id, v.NodeId, v.Culture, v.Segment, v.Node.ContentTypeKey))
            .FirstOrDefaultAsync(ct);

    /// <summary>
    /// The targets of relation <paramref name="name"/> on <paramref name="source"/>, by ordinal. A translation reads the
    /// rows the default variant owns from the default version in the same mode, exactly as the store's overlay does:
    /// every containment except the zone placement (an item moved in the default language is moved in every
    /// language), plus the type's registered <see cref="InvariantRelation"/>s. A variant-only node keeps its own rows.
    /// </summary>
    private async Task<List<Guid>> TargetsAsync(
        SourceVersion source, string name, ContentReadMode mode, ContentReadSnapshot? snapshot, CancellationToken ct)
    {
        var own = await RowsAsync(source.Id, name, ct);
        if (source.Culture.Length == 0 && source.Segment.Length == 0
            || await DefaultVersionIdAsync(source.NodeId, mode, snapshot, ct) is not { } defaultId)
            return own.OrderBy(r => r.Ordinal).Select(r => r.TargetNodeId).ToList();

        var invariantName = _contentTypes?.Get(source.ContentTypeKey) is { } type
                            && _invariants.IsInvariantRelation(type.ClrType, name);
        bool DefaultOwned(RelationRow row)
            => invariantName || (row.Kind == RelationKind.Containment && name != ZoneRelations.Zone);

        var fallback = await RowsAsync(defaultId, name, ct);
        return own.Where(r => !DefaultOwned(r))
            .Concat(fallback.Where(DefaultOwned))
            .OrderBy(r => r.Ordinal)
            .Select(r => r.TargetNodeId)
            .ToList();
    }

    private Task<List<RelationRow>> RowsAsync(Guid versionId, string name, CancellationToken ct)
        => Versions()
            .Where(v => v.Id == versionId)
            .SelectMany(v => v.Relations.Where(r => r.Name == name))
            .Select(r => new RelationRow(r.TargetNodeId, r.Ordinal, r.Kind))
            .ToListAsync(ct);

    /// <summary>
    /// The default variant's version of a node in a read mode: its current draft, its published version, or — in a
    /// snapshot — the captured default version, else the published one (the store's overlay rule).
    /// </summary>
    private async Task<Guid?> DefaultVersionIdAsync(
        Guid nodeId, ContentReadMode mode, ContentReadSnapshot? snapshot, CancellationToken ct)
    {
        var defaults = Versions().DefaultVariant().Where(v => v.NodeId == nodeId && !v.Node.IsDeleted);
        if (mode == ContentReadMode.Draft)
            return await defaults.Where(v => v.IsCurrentDraft).Select(v => (Guid?)v.Id).FirstOrDefaultAsync(ct);

        var published = defaults.Where(v => v.State == ContentVersionState.Published);
        if (mode != ContentReadMode.Snapshot || snapshot == null)
            return await published.Select(v => (Guid?)v.Id).FirstOrDefaultAsync(ct);

        var captured = snapshot.VersionIds;
        return await defaults.Where(v => captured.Contains(v.Id)).Select(v => (Guid?)v.Id).FirstOrDefaultAsync(ct)
               ?? await published.Select(v => (Guid?)v.Id).FirstOrDefaultAsync(ct);
    }

    private IQueryable<ContentVersion> Versions()
        => _context.Set<ContentVersion>().AsNoTracking().IgnoreAutoIncludes();

    public async Task<IReadOnlyDictionary<Guid, RelationNode>> GetNodesAsync(IEnumerable<Guid> nodeIds, CancellationToken ct = default)
    {
        var ids = nodeIds.Distinct().ToList();
        if (ids.Count == 0)
            return new Dictionary<Guid, RelationNode>();

        // Structure is invariant: a node exists when it has a current draft in any variant. A containment target
        // (an article's list, a page's parent) is usually only in the default variant, so reading just the edited
        // variant would call it missing and refuse the save. Prefer the edited variant's title, then the default's.
        var rows = await _context.Set<ContentVersion>()
            .AsNoTracking()
            .IgnoreAutoIncludes()
            .Where(v => ids.Contains(v.NodeId) && v.IsCurrentDraft && !v.Node.IsDeleted)
            .Select(v => new { v.NodeId, v.Node.ContentTypeKey, v.Title, v.Culture, v.Segment })
            .ToListAsync(ct);

        var variant = Variant;
        return rows
            .GroupBy(r => r.NodeId)
            .ToDictionary(
                g => g.Key,
                g =>
                {
                    var best = g.FirstOrDefault(r => r.Culture == variant.Culture && r.Segment == variant.Segment)
                               ?? g.FirstOrDefault(r => r.Culture.Length == 0 && r.Segment.Length == 0)
                               ?? g.First();
                    return new RelationNode(best.NodeId, best.ContentTypeKey, best.Title);
                });
    }

    public async Task<bool> AnyInAnotherSiteAsync(IReadOnlyCollection<Guid> nodeIds, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(nodeIds);
        if (nodeIds.Count == 0 || !_context.SiteFilterEnabled)
            return false;

        var current = _context.CurrentSiteId;
        return await _context.Set<ContentNode>()
            .IgnoreQueryFilters(CmsQueryFilters.SiteOnly)
            .AnyAsync(n => nodeIds.Contains(n.Id) && n.SiteId != null && n.SiteId != current && !n.IsDeleted, ct);
    }

    /// <summary>Every variant's current draft and published version of a node that is not deleted.</summary>
    private IQueryable<ContentVersion> LiveVersions()
        => _context.Set<ContentVersion>()
            .AsNoTracking()
            .IgnoreAutoIncludes()
            .Where(v => (v.IsCurrentDraft || v.State == ContentVersionState.Published) && !v.Node.IsDeleted);
}
