using Microsoft.EntityFrameworkCore;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Variants;

namespace WebWayCMS.Data.Services.Permissions;

/// <summary>
/// Reads items' parents from the containment relations of current drafts (the default variant's when it has one), one
/// query pair per level for every item asked about together: a zone item's zone, the zone's page or container item, a
/// page's parent page, an article's list. Children are read the other way, one query per level.
/// </summary>
public sealed class ContentAncestry : IContentAncestry
{
    /// <summary>How many levels up (or down) are read at most; a deeper chain (or a cycle) stops there.</summary>
    public const int MaxDepth = 64;

    private readonly CmsDbContext _context;

    public ContentAncestry(CmsDbContext context)
    {
        _context = context ?? throw new ArgumentNullException(nameof(context));
    }

    public async Task<ContentItemFacts> DescribeAsync(Guid nodeId, ContentVariant variant, CancellationToken ct = default)
        => (await DescribeManyAsync([nodeId], variant, ct)).GetValueOrDefault(nodeId) ?? ContentItemFacts.None;

    public async Task<IReadOnlyDictionary<Guid, ContentItemFacts>> DescribeManyAsync(
        IReadOnlyCollection<Guid> nodeIds, ContentVariant variant, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(nodeIds);
        var ids = nodeIds.Distinct().ToList();
        var nodes = await _context.Set<ContentNode>().AsNoTracking()
            .Where(n => ids.Contains(n.Id))
            .Select(n => new { n.Id, n.CreatedBy, n.ContentTypeKey })
            .ToListAsync(ct);
        if (nodes.Count == 0)
            return new Dictionary<Guid, ContentItemFacts>();

        var found = nodes.Select(n => n.Id).ToList();
        var drafts = (await _context.Set<ContentVersion>().AsNoTracking()
                .Where(v => found.Contains(v.NodeId) && v.IsCurrentDraft)
                .Select(v => new { v.Id, v.NodeId, v.Culture, v.Segment, v.State, v.CreatedBy })
                .ToListAsync(ct))
            .ToLookup(d => d.NodeId);
        var ancestors = await AncestorsManyAsync(found, ct);
        var described = nodes.Select(n => (Node: n, Draft:
                drafts[n.Id].FirstOrDefault(d => d.Culture == variant.Culture && d.Segment == variant.Segment)
                ?? drafts[n.Id].FirstOrDefault(d => d.Culture.Length == 0 && d.Segment.Length == 0)))
            .ToList();
        var components = await ContentComponents.OfVersionsAsync(_context,
            described.Where(d => d.Draft != null).Select(d => (d.Draft!.Id, d.Node.ContentTypeKey)), ct);

        var facts = new Dictionary<Guid, ContentItemFacts>();
        foreach (var (node, draft) in described)
        {
            var known = new ContentItemFacts(node.CreatedBy?.ToString(), draft?.State, ancestors[node.Id], draft?.CreatedBy?.ToString());
            facts[node.Id] = draft != null && components.TryGetValue(draft.Id, out var component)
                ? known with { ComponentKind = component.Kind, ComponentKey = component.Key }
                : known;
        }
        return facts;
    }

    public async Task<IReadOnlyList<Guid>> AncestorsAsync(Guid nodeId, CancellationToken ct = default)
        => (await AncestorsManyAsync([nodeId], ct))[nodeId];

    public async Task<IReadOnlyCollection<Guid>> DescendantsAsync(IReadOnlyCollection<Guid> nodeIds, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(nodeIds);
        var seen = new HashSet<Guid>(nodeIds);
        var descendants = new List<Guid>();
        var level = nodeIds.Distinct().ToList();
        for (var depth = 0; depth < MaxDepth && level.Count > 0; depth++)
        {
            var parents = level;
            var children = await _context.Set<ContentRelation>().AsNoTracking()
                .Where(r => r.Kind == RelationKind.Containment && parents.Contains(r.TargetNodeId))
                .Join(_context.Set<ContentVersion>().AsNoTracking().Where(v => v.IsCurrentDraft),
                    r => r.SourceVersionId, v => v.Id, (r, v) => v.NodeId)
                .Distinct()
                .ToListAsync(ct);
            level = children.Where(seen.Add).ToList();
            descendants.AddRange(level);
        }
        return descendants;
    }

    /// <summary>
    /// The parents of every item in <paramref name="nodeIds"/>, nearest first, level by level (each level's parents in
    /// name, then id order). The parent rows of all the items are read together, one query pair per level.
    /// </summary>
    private async Task<Dictionary<Guid, IReadOnlyList<Guid>>> AncestorsManyAsync(IReadOnlyCollection<Guid> nodeIds, CancellationToken ct)
    {
        var parentsOf = new Dictionary<Guid, List<Guid>>();
        var level = nodeIds.Distinct().ToList();
        for (var depth = 0; depth < MaxDepth && level.Count > 0; depth++)
        {
            var asked = level;
            var drafts = await _context.Set<ContentVersion>().AsNoTracking()
                .Where(v => asked.Contains(v.NodeId) && v.IsCurrentDraft)
                .Select(v => new { v.Id, v.NodeId, IsDefault = v.Culture == "" && v.Segment == "" })
                .ToListAsync(ct);
            var sources = drafts
                .GroupBy(d => d.NodeId)
                .Select(g => g.OrderByDescending(d => d.IsDefault).First())
                .ToDictionary(d => d.Id, d => d.NodeId);
            var sourceIds = sources.Keys.ToList();
            var rows = await _context.Set<ContentRelation>().AsNoTracking()
                .Where(r => sourceIds.Contains(r.SourceVersionId) && r.Kind == RelationKind.Containment)
                .Select(r => new { r.SourceVersionId, r.TargetNodeId, r.Name })
                .ToListAsync(ct);

            foreach (var child in asked)
                parentsOf[child] = rows
                    .Where(p => sources[p.SourceVersionId] == child)
                    .OrderBy(p => p.Name, StringComparer.Ordinal)
                    .ThenBy(p => p.TargetNodeId)
                    .Select(p => p.TargetNodeId)
                    .ToList();
            level = asked.SelectMany(c => parentsOf[c]).Distinct().Where(p => !parentsOf.ContainsKey(p)).ToList();
        }

        return nodeIds.Distinct().ToDictionary(id => id, id => Walk(id, parentsOf));
    }

    /// <summary>
    /// One item's parents from the rows read, breadth first and without repeats, as deep as <see cref="MaxDepth"/>: every
    /// item it meets was read, since the rows were read to the same depth.
    /// </summary>
    private static IReadOnlyList<Guid> Walk(Guid nodeId, Dictionary<Guid, List<Guid>> parentsOf)
    {
        var ancestors = new List<Guid>();
        var seen = new HashSet<Guid> { nodeId };
        List<Guid> level = [nodeId];
        for (var depth = 0; depth < MaxDepth && level.Count > 0; depth++)
        {
            var next = new List<Guid>();
            foreach (var child in level)
                foreach (var parent in parentsOf[child])
                    if (seen.Add(parent))
                        next.Add(parent);
            ancestors.AddRange(next);
            level = next;
        }
        return ancestors;
    }
}
