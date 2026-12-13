using Microsoft.EntityFrameworkCore;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Caching;
using WebWayCMS.Data.Services.Variants;

namespace WebWayCMS.Data.Services;

/// <inheritdoc cref="IContentRelations"/>
public sealed class ContentRelations : IContentRelations
{
    private readonly CmsDbContext _context;
    private readonly IContentReadContext? _readContext;
    private readonly IContentReadCache? _readCache;
    private readonly IContentVariantScope _variantScope;

    /// <param name="context">The CMS database.</param>
    /// <param name="readContext">
    /// Which versions <see cref="GetTargetsAtReadContextAsync"/> reads; the other queries are live-version
    /// queries and ignore it. Registered in both deployment modes.
    /// </param>
    /// <param name="readCache">Caches published-mode target reads; null when caching is disabled.</param>
    public ContentRelations(
        CmsDbContext context,
        IContentReadContext? readContext = null,
        IContentReadCache? readCache = null,
        IContentVariantScope? variantScope = null)
    {
        _context = context ?? throw new ArgumentNullException(nameof(context));
        _readContext = readContext;
        _readCache = readCache;
        _variantScope = variantScope ?? new ContentVariantScope();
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
        => await _context.Set<ContentVersion>()
            .AsNoTracking()
            .IgnoreAutoIncludes()
            .CurrentDrafts(Variant)
            .Where(v => v.NodeId == sourceNodeId)
            .SelectMany(v => v.Relations.Where(r => r.Name == name))
            .OrderBy(r => r.Ordinal)
            .Select(r => (Guid?)r.TargetNodeId)
            .FirstOrDefaultAsync(ct);

    public async Task<IReadOnlyList<Guid>> GetCurrentDraftTargetsAsync(Guid sourceNodeId, string name, CancellationToken ct = default)
        => await _context.Set<ContentVersion>()
            .AsNoTracking()
            .IgnoreAutoIncludes()
            .CurrentDrafts(Variant)
            .Where(v => v.NodeId == sourceNodeId)
            .SelectMany(v => v.Relations.Where(r => r.Name == name))
            .OrderBy(r => r.Ordinal)
            .Select(r => r.TargetNodeId)
            .ToListAsync(ct);

    public async Task<IReadOnlyList<Guid>> GetTargetsAtReadContextAsync(
        Guid sourceNodeId, string relationName, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(relationName);
        var ctx = _readContext
            ?? throw new InvalidOperationException("Reading relations at the read context needs an IContentReadContext.");

        // Published reads go through the read cache like every store read; never while a transaction is
        // open (it may see uncommitted writes, and must see its own).
        if (ctx.Mode == ContentReadMode.Published && _readCache != null && !_context.HasOpenTransaction)
            return await _readCache.GetOrCreateAsync(
                $"relations:{sourceNodeId}:{relationName}:{ctx.Variants.Key}",
                async token => await LoadTargetsAsync(ctx, sourceNodeId, relationName, token),
                ct);

        return await LoadTargetsAsync(ctx, sourceNodeId, relationName, ct);
    }

    private Task<List<Guid>> LoadTargetsAsync(
        IContentReadContext ctx, Guid sourceNodeId, string relationName, CancellationToken ct)
        => _context.Set<ContentVersion>()
            .AsNoTracking()
            .IgnoreAutoIncludes()
            .AtReadContext(ctx)
            .Where(v => v.NodeId == sourceNodeId)
            .SelectMany(v => v.Relations.Where(r => r.Name == relationName))
            .OrderBy(r => r.Ordinal)
            .Select(r => r.TargetNodeId)
            .ToListAsync(ct);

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

    /// <summary>Every variant's current draft and published version of a node that is not deleted.</summary>
    private IQueryable<ContentVersion> LiveVersions()
        => _context.Set<ContentVersion>()
            .AsNoTracking()
            .IgnoreAutoIncludes()
            .Where(v => (v.IsCurrentDraft || v.State == ContentVersionState.Published) && !v.Node.IsDeleted);
}
