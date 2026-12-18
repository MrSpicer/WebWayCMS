using Microsoft.AspNetCore.Mvc;

using WebWayCMS.Attributes;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Data.Services.Variants;
using WebWayCMS.Linking;
using WebWayCMS.Models.CMSRoute;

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
    private readonly ICMSRouteRegistry _routeRegistry;
    private readonly ICmsLinkBuilder? _links;
    private readonly ISiteContext? _sites;

    public RouteNavigationViewComponent(
        ICMSRouteRegistry routeRegistry,
        ICmsLinkBuilder? links = null,
        ISiteContext? sites = null)
    {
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

        var items = BuildTree(routes);
        return ModeView(config, new RouteNavigationViewModel { Items = items });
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
    private static List<RouteNavigationItem> BuildTree(IEnumerable<CMSRouteDTO> routes)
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
            var parent = FindParent(pattern, byPattern);
            if (parent != null)
                parent.Children.Add(byPattern[pattern]);
            else
                roots.Add(byPattern[pattern]);
        }

        return roots;
    }

    /// <summary>
    /// Walks a pattern's ancestors, shortest trim first, until one is present in the set.
    /// The site root ("/") is never a parent, so it does not swallow every other link.
    /// </summary>
    private static RouteNavigationItem? FindParent(string pattern, Dictionary<string, RouteNavigationItem> byPattern)
    {
        var candidate = pattern.TrimEnd('/');
        while (true)
        {
            var lastSlash = candidate.LastIndexOf('/');
            if (lastSlash <= 0)
                return null;

            candidate = candidate[..lastSlash];
            if (byPattern.TryGetValue(candidate, out var parent))
                return parent;
        }
    }
}
