using System.Text.Json;

using Microsoft.AspNetCore.Mvc;

using WebWayCMS.Attributes;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.Permissions;
using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Data.Services.Variants;
using WebWayCMS.Linking;
using WebWayCMS.Models.CMSRoute;
using WebWayCMS.Models.Page;

namespace WebWayCMS.ViewComponents;

[ContentZoneComponent(
    DisplayName = "Route Navigation",
    Description = "Renders links for every active, non-parameterized CMS route.",
    Category = "Navigation",
    ConfigurationType = typeof(RouteNavigationConfiguration),
    IconClass = "fa-route",
    Order = 20
)]
public class RouteNavigationViewComponent : WidgetViewComponent
{
    /// <summary><see cref="CMSRouteDTO.OwningContentType"/> of a page's own route.</summary>
    private const string PageOwnerType = "Page";

    /// <summary>The data token that names the page a widget's route is on.</summary>
    private const string ParentPageToken = "ParentPageNodeId";

    private readonly ICMSRouteRegistry _routeRegistry;
    private readonly ICmsLinkBuilder? _links;
    private readonly ISiteContext? _sites;
    private readonly IContentStore<PageDTO>? _pages;
    private readonly IContentPermissionFilters? _readFilters;

    /// <param name="pages">The pages the routes belong to.</param>
    /// <param name="readFilters">Leaves out the pages the user may not view; null (or no pages) leaves out none.</param>
    public RouteNavigationViewComponent(
        ICMSRouteRegistry routeRegistry,
        ICmsLinkBuilder? links = null,
        ISiteContext? sites = null,
        IContentStore<PageDTO>? pages = null,
        IContentPermissionFilters? readFilters = null)
    {
        _pages = pages;
        _readFilters = readFilters;
        _routeRegistry = routeRegistry ?? throw new ArgumentNullException(nameof(routeRegistry));
        _links = links;
        _sites = sites;
    }

    public async Task<IViewComponentResult> InvokeAsync(RouteNavigationConfiguration? config = null)
    {
        config ??= new RouteNavigationConfiguration();

        var routes = (await _routeRegistry.GetActiveRoutesAsync(HttpContext.RequestAborted))
            .Where(r => !r.Pattern.Contains('{'))
            .Where(r => !string.IsNullOrWhiteSpace(r.NavigationName))
            .Where(r => config.IncludeReserved || !r.IsReserved);

        routes = config.AdminRoutes
            ? routes.Where(r => AdminPathPrefix.Matches(r.Pattern))
            : routes.Where(r => !AdminPathPrefix.Matches(r.Pattern));

        // The admin's own menu shows every screen, hidden pages too; each screen checks its own rights.
        if (!config.AdminRoutes)
            routes = await ViewableAsync(routes.ToList(), HttpContext.RequestAborted);

        // A route item has one row per culture. Keep the best one in the request's culture chain (falling back to
        // the default row) and give its link the culture prefix. A row from a culture outside the chain is dropped:
        // it has no URL on this site in the request's language, so linking it would 404.
        if (_links != null)
        {
            var rank = RankByCulture(AdminCultureOrder(config) ?? _links.CultureOrder);
            routes = routes
                .Where(r => rank.ContainsKey(r.Culture))
                .GroupBy(r => r.RouteNodeId ?? r.Id)
                .Select(g => g.OrderBy(r => rank[r.Culture]).First())
                .Select(r => r with { Pattern = _links.Url(r.Pattern) })
                .ToList();
        }

        var items = BuildTree(routes, _links?.Url("/"));
        return ModeView(config, new RouteNavigationViewModel { Items = items });
    }

    /// <summary>
    /// The routes without those of a page that is hidden, or below a hidden one, or that the user may not view: its own, and
    /// those of the widgets on it. A route that belongs to no page stays.
    /// </summary>
    private async Task<IReadOnlyList<CMSRouteDTO>> ViewableAsync(IReadOnlyList<CMSRouteDTO> routes, CancellationToken ct)
    {
        if (_pages == null || !routes.Any(r => PageOf(r) != null))
            return routes;
        var pages = await _pages.GetAllAsync(ct);
        var hidden = HiddenBranches(pages);
        routes = routes.Where(r => PageOf(r) is not { } page || !hidden.Contains(page)).ToList();
        if (_readFilters == null)
            return routes;
        // Every page from the shared data cache, decided for this user after it. Only a refusal counts: a page missing for
        // another reason has its own answer.
        await _readFilters.VisibleAsync("pages", pages, ct);
        return routes.Where(r => PageOf(r) is not { } page || !_readFilters.WasRefused(page)).ToList();
    }

    /// <summary>The pages marked Hidden and every page below them.</summary>
    private static HashSet<Guid> HiddenBranches(IReadOnlyList<PageDTO> pages)
    {
        var children = pages.ToLookup(p => p.Version.TargetOf(PageModel.ParentRelation), p => p.Version.NodeId);
        var hidden = new HashSet<Guid>();
        var queue = new Queue<Guid>(pages.Where(p => p.IsHidden()).Select(p => p.Version.NodeId));
        while (queue.TryDequeue(out var page))
            if (hidden.Add(page))
                foreach (var child in children[page])
                    queue.Enqueue(child);
        return hidden;
    }

    /// <summary>The page a route shows: its owner, or the page its widget is on; null for any other route.</summary>
    private static Guid? PageOf(CMSRouteDTO route)
    {
        if (route.OwningContentType == PageOwnerType)
            return route.OwningContentNodeId;
        try
        {
            return JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(route.DataTokensJson) is { } tokens
                && tokens.TryGetValue(ParentPageToken, out var token)
                && Guid.TryParse(token.ToString(), out var page)
                    ? page
                    : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// The admin menu follows the admin's selected language, like the labels around it, even on a culture-neutral
    /// screen whose content stays in the default variant. Null for a public menu, or with no recorded selection.
    /// </summary>
    private IReadOnlyList<string>? AdminCultureOrder(RouteNavigationConfiguration config)
    {
        if (!config.AdminRoutes || _sites == null)
            return null;

        var cultures = _sites.Cultures;
        var selected = AdminCultureSelection.ResolveEnabledCulture(
            HttpContext.Items[AdminCultureSelection.SelectionItemKey] as string, cultures);
        if (selected == null)
            return null;

        return ContentVariantFallback.ChainFor(AdminCultureSelection.VariantFor(selected, cultures), cultures)
            .Entries.Select(e => e.Culture).ToList();
    }

    private static Dictionary<string, int> RankByCulture(IReadOnlyList<string> order)
    {
        var rank = new Dictionary<string, int>(StringComparer.Ordinal);
        for (var i = 0; i < order.Count; i++)
            rank.TryAdd(order[i], i);
        return rank;
    }

    /// <summary>
    /// Nests the surviving routes by path segment, each level sorted by navigation name (case-insensitive, then path):
    /// a route becomes a child of its nearest
    /// surviving ancestor pattern, or a root item when it has none. Filtering happens before
    /// nesting, so a filtered-out parent's children rise to the top level.
    /// </summary>
    /// <param name="siteRoot">The site root's link in the request's language ("/fr"); null when links carry no prefix.</param>
    private static List<RouteNavigationItem> BuildTree(IEnumerable<CMSRouteDTO> routes, string? siteRoot)
    {
        var byPattern = new Dictionary<string, RouteNavigationItem>(StringComparer.OrdinalIgnoreCase);
        var ordered = new List<string>();

        foreach (var route in routes)
        {
            if (byPattern.ContainsKey(route.Pattern))
                continue;

            byPattern[route.Pattern] = new RouteNavigationItem
            {
                Title = route.NavigationName!,
                Path = route.Pattern
            };
            ordered.Add(route.Pattern);
        }

        // Route rows come back in match order (ties between same-length patterns are arbitrary), so every level is
        // sorted by its label, then path: the menu stays stable when a publish rewrites route rows.
        ordered = ordered
            .OrderBy(p => byPattern[p].Title, StringComparer.OrdinalIgnoreCase)
            .ThenBy(p => p, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var roots = new List<RouteNavigationItem>();
        foreach (var pattern in ordered)
        {
            var parent = FindParent(pattern, byPattern, siteRoot?.TrimEnd('/'));
            if (parent != null)
                parent.Children.Add(byPattern[pattern]);
            else
                roots.Add(byPattern[pattern]);
        }

        return roots;
    }

    /// <summary>
    /// Walks a pattern's ancestors, shortest trim first, until one is present in the set.
    /// The site root ("/", or its culture-prefixed link) is never a parent, so it does not swallow every other link.
    /// </summary>
    private static RouteNavigationItem? FindParent(string pattern, Dictionary<string, RouteNavigationItem> byPattern, string? siteRoot)
    {
        var candidate = pattern.TrimEnd('/');
        while (true)
        {
            var lastSlash = candidate.LastIndexOf('/');
            if (lastSlash <= 0)
                return null;

            candidate = candidate[..lastSlash];
            if (string.Equals(candidate, siteRoot, StringComparison.OrdinalIgnoreCase))
                return null;
            if (byPattern.TryGetValue(candidate, out var parent))
                return parent;
        }
    }
}
