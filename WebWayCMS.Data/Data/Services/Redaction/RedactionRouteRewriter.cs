using Microsoft.EntityFrameworkCore;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Slugs;

namespace WebWayCMS.Data.Services.Redaction;

/// <summary>
/// The route part of a redaction. It rewrites the URL and link text of the item's own route rows (never their technical
/// JSON, which holds no editor's text), then moves the URLs built on them:
/// the item's child pages (all depths) and the widgets on those pages. Every other row is left alone, whatever text it holds.
/// </summary>
internal sealed class RedactionRouteRewriter
{
    // Written on the rows by the page model and the widget route registration (Core).
    private const string DerivedToken = "\"RouteMode\":\"Derived\"";
    private const string ParentPageToken = "\"ParentPageNodeId\":\"";

    private readonly CmsDbContext _context;
    private readonly ICMSRouteService _routes;

    public RedactionRouteRewriter(CmsDbContext context, ICMSRouteService routes)
    {
        _context = context;
        _routes = routes;
    }

    /// <summary>A row's URL before and after the redaction (the same when it does not move).</summary>
    private sealed record Move(string Culture, string Old, string New);

    /// <summary>Rewrites the rows; returns the first refusal (the caller rolls back), or null.</summary>
    public async Task<string?> RewriteAsync(ContentNode node, string searchText, string replacement, CancellationToken ct)
    {
        var all = await _routes.GetAllRoutesAsync(ct);
        var own = new List<Move>();
        foreach (var route in all.Where(r => r.OwningContentNodeId == node.Id || r.RouteNodeId == node.Id))
        {
            var count = 0;
            var updated = route with
            {
                Pattern = OwnPattern(route, node.Id, all, searchText, replacement, ref count),
                NavigationName = route.NavigationName == null
                    ? null
                    : RedactionText.Replace(route.NavigationName, searchText, replacement, ref count),
            };
            own.Add(new Move(route.Culture, route.Pattern, updated.Pattern));
            if (count > 0 && await SaveAsync(updated, ct) is { } refused)
                return refused;
        }

        return own.Any(m => m.Old != m.New) ? await MoveDependentsAsync(node, own, all, ct) : null;
    }

    /// <summary>
    /// The new pattern of one of the item's own rows. Only the part that comes from the item changes: the last segment
    /// (the slug) of a derived page URL, and what follows the page's URL in a widget's.
    /// </summary>
    private static string OwnPattern(
        CMSRouteDTO route, Guid nodeId, IReadOnlyList<CMSRouteDTO> all, string searchText, string replacement, ref int count)
    {
        var isWidget = route.DataTokensJson.Contains(ParentPageToken, StringComparison.Ordinal);
        if (!isWidget && IsDerived(route))
        {
            // A derived URL comes from the page's slug, not from the route item it was projected from.
            if (route.OwningContentNodeId != nodeId)
                return route.Pattern;
            var slugStart = route.Pattern.LastIndexOf('/') + 1;
            var before = count;
            var slug = RedactionText.Replace(route.Pattern[slugStart..], searchText, replacement, ref count);
            return count == before ? route.Pattern : route.Pattern[..slugStart] + SlugNormalizer.Normalize(slug);
        }

        var kept = isWidget
            ? all.Where(p => IsOnPage(route, p.OwningContentNodeId) && IsUnder(route.Pattern, p.Pattern))
                .Select(p => p.Pattern.Length).DefaultIfEmpty(0).Max()
            : 0;
        return route.Pattern[..kept]
            + RedactionText.Replace(route.Pattern[kept..], searchText, SlugNormalizer.Normalize(replacement), ref count);
    }

    /// <summary>Moves the rows built on the item's URLs: breadth-first, so a page's new URL is known before its children's.</summary>
    private async Task<string?> MoveDependentsAsync(
        ContentNode node, IReadOnlyList<Move> own, IReadOnlyList<CMSRouteDTO> all, CancellationToken ct)
    {
        var visited = new HashSet<Guid> { node.Id };
        var queue = new Queue<(Guid PageId, IReadOnlyList<Move> Moves)>();
        queue.Enqueue((node.Id, own));
        while (queue.Count > 0)
        {
            var (pageId, moves) = queue.Dequeue();
            foreach (var widgetRoute in all.Where(r => r.OwningContentNodeId != node.Id && IsOnPage(r, pageId)))
            {
                if (await FollowAsync(widgetRoute, moves, ct) is { Refused: { } refused })
                    return refused;
            }

            foreach (var childId in await ChildrenAsync(node.ContentTypeKey, pageId, ct))
            {
                if (!visited.Add(childId))
                    continue;
                var childMoves = new List<Move>();
                foreach (var route in all.Where(r => r.OwningContentNodeId == childId))
                {
                    // An explicit route is the child's own text, not built on its parent's URL.
                    var (pattern, refused) = IsDerived(route)
                        ? await FollowAsync(route, moves, ct)
                        : (route.Pattern, null);
                    if (refused != null)
                        return refused;
                    childMoves.Add(new Move(route.Culture, route.Pattern, pattern));
                }
                // A page with no URL of its own (unpublished) leaves its children on the URL above it.
                queue.Enqueue((childId, childMoves.Count > 0 ? childMoves : moves));
            }
        }
        return null;
    }

    /// <summary>Moves a row with the page URL it is built on: that of its culture, else the default culture's.</summary>
    private async Task<(string Pattern, string? Refused)> FollowAsync(
        CMSRouteDTO route, IReadOnlyList<Move> moves, CancellationToken ct)
    {
        var culture = moves.Any(m => m.Culture == route.Culture) ? route.Culture : string.Empty;
        var move = moves.Where(m => m.Culture == culture && IsUnder(route.Pattern, m.Old)).MaxBy(m => m.Old.Length);
        if (move == null || move.Old == move.New)
            return (route.Pattern, null);
        var pattern = move.New.TrimEnd('/') + route.Pattern[move.Old.Length..];
        return (pattern, await SaveAsync(route with { Pattern = pattern }, ct));
    }

    private async Task<string?> SaveAsync(CMSRouteDTO route, CancellationToken ct)
    {
        var result = await _routes.UpsertAsync(route, ct);
        return result.Success ? null : result.ErrorMessage ?? "A route pattern could not be updated.";
    }

    /// <summary>The pages whose live or draft version is contained in <paramref name="parentId"/>.</summary>
    private Task<List<Guid>> ChildrenAsync(string contentType, Guid parentId, CancellationToken ct)
        => _context.Set<ContentVersion>().AsNoTracking()
            .Where(v => v.Node.ContentTypeKey == contentType
                && (v.IsCurrentDraft || v.State == ContentVersionState.Published)
                && v.Relations.Any(r => r.Kind == RelationKind.Containment && r.TargetNodeId == parentId))
            .Select(v => v.NodeId)
            .Distinct()
            .ToListAsync(ct);

    /// <summary>A row with no route item is a generated one, so it counts as derived.</summary>
    private static bool IsDerived(CMSRouteDTO route)
        => route.RouteNodeId == null || route.DataTokensJson.Contains(DerivedToken, StringComparison.Ordinal);

    private static bool IsOnPage(CMSRouteDTO route, Guid? pageId)
        => route.DataTokensJson.Contains($"{ParentPageToken}{pageId}\"", StringComparison.Ordinal);

    private static bool IsUnder(string pattern, string parent)
        => pattern.StartsWith(parent + "/", StringComparison.OrdinalIgnoreCase);
}
