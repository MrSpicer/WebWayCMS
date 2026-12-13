using Microsoft.EntityFrameworkCore;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Variants;

namespace WebWayCMS.Data.Services;

/// <summary>
/// Hides content whose containment parent is not visible in the read context: a child is visible only
/// while every node up its containment chain has a published version in a variant of the read chain. Scoped (one per request), so
/// each node's answer is looked up once per request and shared by every <see cref="ContentStore{T}"/>.
/// </summary>
/// <remarks>
/// Draft reads skip the filter (every node has a current draft). Snapshot reads treat a node the
/// snapshot governs as visible (it is pinned to its captured version) and apply the published rule to
/// everything else.
/// </remarks>
public sealed class ContainmentVisibility
{
    private readonly CmsDbContext _context;
    private readonly IContentReadContext _readContext;
    private readonly Dictionary<Guid, bool> _visible = new();

    public ContainmentVisibility(CmsDbContext context, IContentReadContext readContext)
    {
        _context = context ?? throw new ArgumentNullException(nameof(context));
        _readContext = readContext ?? throw new ArgumentNullException(nameof(readContext));
    }

    /// <summary><paramref name="rows"/> without the ones whose containment chain is not visible.</summary>
    public async Task<List<T>> FilterVisibleAsync<T>(List<T> rows, CancellationToken ct = default)
        where T : class, IVersionedContent
    {
        if (_readContext.Mode == ContentReadMode.Draft || !rows.Any(r => Parents(r.Version).Any()))
            return rows;

        await ResolveAsync(rows.SelectMany(r => Parents(r.Version)), ct);
        return rows.Where(r => IsGoverned(r.Version.NodeId) || Parents(r.Version).All(p => _visible[p])).ToList();
    }

    /// <summary><paramref name="row"/>, or null when its containment chain is not visible.</summary>
    public async Task<T?> FilterVisibleAsync<T>(T? row, CancellationToken ct = default)
        where T : class, IVersionedContent
    {
        if (row == null) return null;
        var kept = await FilterVisibleAsync([row], ct);
        return kept.Count == 0 ? null : row;
    }

    private static IEnumerable<Guid> Parents(ContentVersion version)
        => version.Relations.Where(r => r.Kind == RelationKind.Containment).Select(r => r.TargetNodeId);

    private bool IsGoverned(Guid nodeId)
        => _readContext.Mode == ContentReadMode.Snapshot
        && _readContext.Snapshot is { } snapshot
        && snapshot.GovernedNodeIds.Contains(nodeId);

    /// <summary>
    /// Fills the memo for <paramref name="nodeIds"/> and every ancestor: one query per level loads the
    /// read-context versions of the nodes not answered yet, then each node is visible when it has one and
    /// all of its own containment parents are visible.
    /// </summary>
    private async Task ResolveAsync(IEnumerable<Guid> nodeIds, CancellationToken ct)
    {
        var parentsOf = new Dictionary<Guid, List<Guid>?>();
        var pending = nodeIds.Where(n => !_visible.ContainsKey(n)).Distinct().ToList();
        while (pending.Count > 0)
        {
            var batch = pending.Where(n => !IsGoverned(n)).ToList();
            var versions = batch.Count == 0 ? [] : await PublishedInChainAsync(batch, ct);

            foreach (var node in pending)
            {
                // A governed node is pinned to its snapshot version, so nothing above it is consulted.
                if (IsGoverned(node))
                {
                    parentsOf[node] = [];
                    continue;
                }
                parentsOf[node] = ParentsOf(versions.Where(v => v.NodeId == node).ToList());
            }

            pending = parentsOf.Values
                .Where(p => p != null)
                .SelectMany(p => p!)
                .Where(n => !_visible.ContainsKey(n) && !parentsOf.ContainsKey(n))
                .Distinct()
                .ToList();
        }

        foreach (var node in parentsOf.Keys)
            Visit(node, parentsOf, []);
    }

    /// <summary>Resolves one node depth-first; a containment cycle fails closed (hidden).</summary>
    private bool Visit(Guid node, Dictionary<Guid, List<Guid>?> parentsOf, HashSet<Guid> onPath)
    {
        if (_visible.TryGetValue(node, out var known))
            return known;
        if (!onPath.Add(node))
            return false;

        var parents = parentsOf[node];
        var visible = parents != null && parents.All(p => Visit(p, parentsOf, onPath));
        onPath.Remove(node);
        _visible[node] = visible;
        return visible;
    }

    /// <summary>
    /// The published versions of <paramref name="nodeIds"/> in any variant of the read chain (always including the
    /// default variant). A node is readable in this context when it has one: a translation that is live while its
    /// default version is not, or a node that exists only in a translation, still makes its children visible.
    /// </summary>
    private async Task<List<ContentVersion>> PublishedInChainAsync(List<Guid> nodeIds, CancellationToken ct)
    {
        var entries = _readContext.Variants.Entries;
        var cultures = entries.Select(e => e.Culture).Distinct().ToList();
        var segments = entries.Select(e => e.Segment).Distinct().ToList();
        var versions = await _context.Set<ContentVersion>().AsNoTracking()
            .Where(v => nodeIds.Contains(v.NodeId)
                     && !v.Node.IsDeleted
                     && v.State == ContentVersionState.Published
                     && cultures.Contains(v.Culture)
                     && segments.Contains(v.Segment))
            .ToListAsync(ct);
        return versions.Where(v => entries.Contains(new ContentVariant(v.Culture, v.Segment))).ToList();
    }

    /// <summary>
    /// A node's containment parents from its readable versions, or null when it has none (not visible). Containment
    /// is invariant, so the default version's rows win when the default is live; the zone placement varies per
    /// variant, so it comes from the best-ranked version (the one the read selects), as does everything for a node
    /// with no live default version.
    /// </summary>
    private List<Guid>? ParentsOf(List<ContentVersion> versions)
    {
        if (versions.Count == 0)
            return null;

        var entries = _readContext.Variants.Entries.ToList();
        var selected = versions.OrderBy(v => entries.IndexOf(new ContentVariant(v.Culture, v.Segment))).First();
        var invariantSource = versions.FirstOrDefault(v => v.Culture.Length == 0 && v.Segment.Length == 0) ?? selected;
        return selected.Relations.Where(r => r.Kind == RelationKind.Containment && r.Name == ZoneRelations.Zone)
            .Concat(invariantSource.Relations.Where(r => r.Kind == RelationKind.Containment && r.Name != ZoneRelations.Zone))
            .Select(r => r.TargetNodeId)
            .ToList();
    }
}
