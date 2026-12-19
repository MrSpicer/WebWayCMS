using System.Text.Json;

using Microsoft.AspNetCore.Http;

using WebWayCMS.Controllers;
using WebWayCMS.Controllers.Admin.Handlers;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.Lifecycle;
using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Data.Services.Variants;
using WebWayCMS.Data.Slugs;
using WebWayCMS.Forms;
using WebWayCMS.Interfaces;
using WebWayCMS.Mapping;
using WebWayCMS.Models.ContentZone;
using WebWayCMS.Models.PageHistory;
using WebWayCMS.Models.Shared;
using WebWayCMS.Pages;
using WebWayCMS.Services;
using WebWayCMS.Services.ContentWriting;
using WebWayCMS.Services.Relations;

namespace WebWayCMS.Models.Page;

/// <summary>Builds the URL tree of a set of pages from their route rows and parent relations (site navigation and the admin list).</summary>
internal static class PageTreeBuilder
{
    /// <summary>The page's parent page node, read from its version's <see cref="PageModel.ParentRelation"/>.</summary>
    public static Guid? ParentOf(PageDTO page) => page.Version.TargetOf(PageModel.ParentRelation);

    /// <summary>
    /// Orders route rows by the read chain's cultures, so the tree's "first row per page" is that page's row in the
    /// best requested culture (falling back to the default culture's). A row from a culture outside the chain is
    /// dropped: the page has no URL in the request's language, and linking a translation's pattern would 404. The
    /// admin reads the default chain, so its paths are unchanged.
    /// </summary>
    public static List<CMSRouteDTO> OrderRoutesForRead(IContentReadContext? readContext, List<CMSRouteDTO> routes)
    {
        if (readContext == null)
            return routes;

        var rank = new Dictionary<string, int>(StringComparer.Ordinal);
        for (var i = 0; i < readContext.Variants.Entries.Count; i++)
            rank.TryAdd(readContext.Variants.Entries[i].Culture, i);

        return routes
            .Where(r => rank.ContainsKey(r.Culture))
            .OrderBy(r => rank[r.Culture])
            .ToList();
    }

    [System.Diagnostics.CodeAnalysis.ExcludeFromCodeCoverage]
    public static List<PageTreeNode> BuildTree(
        List<PageDTO> pages, List<CMSRouteDTO> activeRoutes, HashSet<Guid> publishedNodeIds, HashSet<Guid> pendingPages,
        string viewCulture, Dictionary<Guid, string> cultureRoutes)
    {
        var routeMap = activeRoutes
            .Where(r => r.OwningContentType == "Page" && r.OwningContentNodeId.HasValue)
            .GroupBy(r => r.OwningContentNodeId!.Value)
            .ToDictionary(g => g.Key, g => g.First());

        var pageRouteMap = BuildPageRouteMap(pages, routeMap);

        var sortedPages = pages
            .Where(p => pageRouteMap.ContainsKey(p.Version.Node.Id))
            .OrderBy(p => pageRouteMap[p.Version.Node.Id])
            .ToList();

        var roots = new List<PageTreeNode>();
        var nodeMap = new Dictionary<string, PageTreeNode>(StringComparer.OrdinalIgnoreCase);

        foreach (var page in sortedPages)
        {
            if (!pageRouteMap.TryGetValue(page.Version.Node.Id, out var currentRoute))
                continue;

            if (currentRoute == "/")
            {
                if (!nodeMap.TryGetValue("/", out var rootNode))
                {
                    rootNode = new PageTreeNode
                    {
                        Path = "/",
                        Title = page.Version.Title,
                        PageNodeId = page.Version.Node.Id,
                        IsPublished = IsNodePublished(page.Version.Node.Id, publishedNodeIds),
                        HasPendingChanges = HasPendingChanges(page.Version.Node.Id, publishedNodeIds, pendingPages),
                        IsHidden = page.Version.Node.IsHidden,
                        ModificationDate = page.Version.CreatedUtc,
                        SourceCulture = page.Version.Culture,
                        SourceSegment = page.Version.Segment
                    };
                    nodeMap["/"] = rootNode;
                    roots.Insert(0, rootNode);
                }
                else
                {
                    rootNode.Title = page.Version.Title;
                    rootNode.PageNodeId = page.Version.Node.Id;
                    rootNode.IsPublished = IsNodePublished(page.Version.Node.Id, publishedNodeIds);
                    rootNode.HasPendingChanges = HasPendingChanges(page.Version.Node.Id, publishedNodeIds, pendingPages);
                    rootNode.IsHidden = page.Version.Node.IsHidden;
                    rootNode.ModificationDate = page.Version.CreatedUtc;
                    rootNode.SourceCulture = page.Version.Culture;
                    rootNode.SourceSegment = page.Version.Segment;
                }
                continue;
            }

            var segments = currentRoute.Trim('/').Split('/', StringSplitOptions.RemoveEmptyEntries);
            var currentPath = "";

            for (int i = 0; i < segments.Length; i++)
            {
                currentPath = "/" + string.Join("/", segments.Take(i + 1));
                var isLeaf = i == segments.Length - 1;

                if (!nodeMap.TryGetValue(currentPath, out var node))
                {
                    node = new PageTreeNode
                    {
                        Path = currentPath,
                        Title = isLeaf ? page.Version.Title : segments[i],
                        PageNodeId = isLeaf ? page.Version.Node.Id : null,
                        IsPublished = isLeaf && IsNodePublished(page.Version.Node.Id, publishedNodeIds),
                        HasPendingChanges = isLeaf && HasPendingChanges(page.Version.Node.Id, publishedNodeIds, pendingPages),
                        IsHidden = isLeaf && page.Version.Node.IsHidden,
                        ModificationDate = isLeaf ? page.Version.CreatedUtc : null,
                        SourceCulture = isLeaf ? page.Version.Culture : string.Empty,
                        SourceSegment = isLeaf ? page.Version.Segment : string.Empty
                    };
                    nodeMap[currentPath] = node;

                    if (i == 0)
                    {
                        roots.Add(node);
                    }
                    else
                    {
                        var parentPath = "/" + string.Join("/", segments.Take(i));
                        if (nodeMap.TryGetValue(parentPath, out var parentNode))
                        {
                            parentNode.Children.Add(node);
                        }
                    }
                }
                else if (isLeaf)
                {
                    node.Title = page.Version.Title;
                    node.PageNodeId = page.Version.Node.Id;
                    node.IsPublished = IsNodePublished(page.Version.Node.Id, publishedNodeIds);
                    node.HasPendingChanges = HasPendingChanges(page.Version.Node.Id, publishedNodeIds, pendingPages);
                    node.IsHidden = page.Version.Node.IsHidden;
                    node.ModificationDate = page.Version.CreatedUtc;
                    node.SourceCulture = page.Version.Culture;
                    node.SourceSegment = page.Version.Segment;
                }
            }
        }

        var descendants = CountDescendants(pages);
        foreach (var node in nodeMap.Values)
        {
            if (node.PageNodeId is not { } id)
                continue;
            node.DescendantCount = descendants.GetValueOrDefault(id);
            // The View link: the page's public URL in the selected culture. A published row in that culture has
            // its own route rows (its translated slug); a page live only through the fallback keeps the default
            // pattern under the culture's prefix — the URL its visitors get.
            if (node.IsPublished)
            {
                var pattern = cultureRoutes.GetValueOrDefault(id, node.Path);
                node.ViewUrl = viewCulture.Length == 0
                    ? pattern
                    : string.Equals(pattern, "/", StringComparison.Ordinal)
                        ? "/" + viewCulture
                        : "/" + viewCulture + pattern;
            }
        }

        return roots;
    }

    /// <summary>
    /// Each page's descendant pages at every depth, through the parent relation of the current drafts
    /// (what a delete takes with it), whatever their URLs. A parent cycle counts each page once.
    /// </summary>
    private static Dictionary<Guid, int> CountDescendants(List<PageDTO> pages)
    {
        var children = pages
            .Where(p => ParentOf(p).HasValue)
            .GroupBy(p => ParentOf(p)!.Value)
            .ToDictionary(g => g.Key, g => g.Select(p => p.Version.Node.Id).ToList());

        var counts = new Dictionary<Guid, int>();
        foreach (var page in pages)
        {
            var root = page.Version.Node.Id;
            var seen = new HashSet<Guid> { root };
            var queue = new Queue<Guid>();
            queue.Enqueue(root);
            while (queue.Count > 0)
            {
                foreach (var child in children.GetValueOrDefault(queue.Dequeue()) ?? [])
                {
                    if (seen.Add(child))
                        queue.Enqueue(child);
                }
            }
            counts[root] = seen.Count - 1;
        }
        return counts;
    }

    public static Dictionary<Guid, string> BuildPageRouteMap(List<PageDTO> pages, Dictionary<Guid, CMSRouteDTO> routeMap)
    {
        var pageRouteMap = new Dictionary<Guid, string>();

        // Pages with a route row use its pattern directly.
        foreach (var page in pages)
        {
            if (routeMap.TryGetValue(page.Version.Node.Id, out var route))
                pageRouteMap[page.Version.Node.Id] = route.Pattern;
        }

        // Pages with no route row (unpublished) derive their path by walking their parent relation, so
        // unpublished children nest under their parent instead of surfacing at root.
        var unresolved = pages.Where(p => !pageRouteMap.ContainsKey(p.Version.Node.Id)).ToList();
        while (unresolved.Count > 0)
        {
            var progressed = false;
            foreach (var page in unresolved.ToList())
            {
                var parentId = ParentOf(page);
                if (parentId.HasValue && pageRouteMap.TryGetValue(parentId.Value, out var parentPath))
                {
                    pageRouteMap[page.Version.Node.Id] = CombinePath(parentPath, System.Net.WebUtility.UrlDecode(page.Version.Slug));
                    unresolved.Remove(page);
                    progressed = true;
                }
            }

            if (!progressed)
                break;
        }

        foreach (var page in unresolved)
            pageRouteMap[page.Version.Node.Id] = DerivePatternFromSlug(page.Version.Slug);

        return pageRouteMap;
    }

    private static string CombinePath(string parentPath, string slug)
    {
        var trimmed = parentPath.TrimEnd('/');
        return (trimmed.Length == 0 ? string.Empty : trimmed) + "/" + slug;
    }

    private static bool IsNodePublished(Guid nodeId, HashSet<Guid> publishedNodeIds)
        => publishedNodeIds.Contains(nodeId);

    private static bool HasPendingChanges(Guid nodeId, HashSet<Guid> publishedNodeIds, HashSet<Guid> pendingPages)
        => publishedNodeIds.Contains(nodeId) && pendingPages.Contains(nodeId);

    private static string DerivePatternFromSlug(string slug)
    {
        var decoded = System.Net.WebUtility.UrlDecode(slug);
        if (string.Equals(decoded, "home", StringComparison.OrdinalIgnoreCase))
            return "/";
        return "/" + decoded;
    }
}
