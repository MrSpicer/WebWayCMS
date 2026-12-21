using Microsoft.EntityFrameworkCore;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Variants;

namespace WebWayCMS.Data.Services.Permissions;

/// <summary>
/// Reads an item's parents from the containment relations of current drafts (the default variant's when it has one), one
/// query pair per level: a zone item's zone, the zone's page or container item, a page's parent page, an article's list.
/// </summary>
public sealed class ContentAncestry : IContentAncestry
{
    /// <summary>How many levels up are read at most; a deeper chain (or a cycle) stops there.</summary>
    public const int MaxDepth = 64;

    private readonly CmsDbContext _context;

    public ContentAncestry(CmsDbContext context)
    {
        _context = context ?? throw new ArgumentNullException(nameof(context));
    }

    public async Task<ContentItemFacts> DescribeAsync(Guid nodeId, ContentVariant variant, CancellationToken ct = default)
    {
        var node = await _context.Set<ContentNode>().AsNoTracking()
            .Where(n => n.Id == nodeId)
            .Select(n => new { n.CreatedBy })
            .FirstOrDefaultAsync(ct);
        if (node == null)
            return ContentItemFacts.None;

        var drafts = await _context.Set<ContentVersion>().AsNoTracking()
            .Where(v => v.NodeId == nodeId && v.IsCurrentDraft)
            .Select(v => new { v.Culture, v.Segment, v.State })
            .ToListAsync(ct);
        var draft = drafts.FirstOrDefault(d => d.Culture == variant.Culture && d.Segment == variant.Segment)
            ?? drafts.FirstOrDefault(d => d.Culture.Length == 0 && d.Segment.Length == 0);

        return new ContentItemFacts(node.CreatedBy?.ToString(), draft?.State, await AncestorsAsync(nodeId, ct));
    }

    public async Task<IReadOnlyList<Guid>> AncestorsAsync(Guid nodeId, CancellationToken ct = default)
    {
        var ancestors = new List<Guid>();
        var seen = new HashSet<Guid> { nodeId };
        List<Guid> level = [nodeId];
        for (var depth = 0; depth < MaxDepth && level.Count > 0; depth++)
        {
            var drafts = await _context.Set<ContentVersion>().AsNoTracking()
                .Where(v => level.Contains(v.NodeId) && v.IsCurrentDraft)
                .Select(v => new { v.Id, v.NodeId, IsDefault = v.Culture == "" && v.Segment == "" })
                .ToListAsync(ct);
            var sources = drafts
                .GroupBy(d => d.NodeId)
                .Select(g => g.OrderByDescending(d => d.IsDefault).First())
                .ToDictionary(d => d.Id, d => d.NodeId);
            var sourceIds = sources.Keys.ToList();
            var parents = await _context.Set<ContentRelation>().AsNoTracking()
                .Where(r => sourceIds.Contains(r.SourceVersionId) && r.Kind == RelationKind.Containment)
                .Select(r => new { r.SourceVersionId, r.TargetNodeId, r.Name })
                .ToListAsync(ct);

            var next = new List<Guid>();
            foreach (var child in level)
            {
                var found = parents
                    .Where(p => sources[p.SourceVersionId] == child)
                    .OrderBy(p => p.Name, StringComparer.Ordinal)
                    .ThenBy(p => p.TargetNodeId);
                foreach (var parent in found)
                    if (seen.Add(parent.TargetNodeId))
                        next.Add(parent.TargetNodeId);
            }
            ancestors.AddRange(next);
            level = next;
        }
        return ancestors;
    }
}
