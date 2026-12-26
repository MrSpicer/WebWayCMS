using Microsoft.Extensions.Options;

using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Data.Services.Themes;
using WebWayCMS.Data.Services.Variants;
using WebWayCMS.Models.Page;
using WebWayCMS.Services.Themes;

namespace WebWayCMS.Startup;

/// <inheritdoc />
/// <remarks>
/// A page is on the admin side when its URL is: its published route's, or, for a page that was never published, the one its
/// draft would get (an explicit route item, else its slug below its parents).
/// </remarks>
internal sealed class PageThemeResolver : IPageThemeResolver
{
    /// <summary>How many parents a draft's URL is followed up; a longer chain (or a cycle) stops there.</summary>
    internal const int MaxDepth = 64;

    private readonly ISiteContext _siteContext;
    private readonly ISiteRegistry _registry;
    private readonly IThemeCatalog _catalog;
    private readonly ICMSRouteService _routes;
    private readonly ThemesOptions _options;
    private readonly IContentStore<PageDTO>? _pages;
    private readonly IContentStore<RouteDTO>? _routeItems;
    private readonly IContentVariantScope? _variants;

    public PageThemeResolver(
        ISiteContext siteContext,
        ISiteRegistry registry,
        IThemeCatalog catalog,
        ICMSRouteService routes,
        IOptions<ThemesOptions> options,
        IContentStore<PageDTO>? pages = null,
        IContentStore<RouteDTO>? routeItems = null,
        IContentVariantScope? variants = null)
    {
        _siteContext = siteContext ?? throw new ArgumentNullException(nameof(siteContext));
        _registry = registry ?? throw new ArgumentNullException(nameof(registry));
        _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
        _routes = routes ?? throw new ArgumentNullException(nameof(routes));
        _options = (options ?? throw new ArgumentNullException(nameof(options))).Value;
        _pages = pages;
        _routeItems = routeItems;
        _variants = variants;
    }

    public async Task<string?> ResolvePageThemeAsync(Guid? pageNodeId, bool isLayout = false, CancellationToken ct = default)
    {
        if (_siteContext.SiteId is not { } siteId || _registry.ThemesOf(siteId) is not { } themes)
            return null;
        var admin = !isLayout && pageNodeId is { } id && await IsAdminPageAsync(id, ct);
        if (_options.Ignores(admin))
            return null;
        return SiteThemeResolution.Resolve(_catalog, siteId, admin ? themes.AdminTheme : themes.PublicTheme, admin);
    }

    private async Task<bool> IsAdminPageAsync(Guid pageNodeId, CancellationToken ct)
    {
        // The side is the default language's: a page has one, whatever language is being edited.
        using var _ = _variants?.Use(ContentVariant.Default);
        var node = pageNodeId;
        for (var depth = 0; depth < MaxDepth; depth++)
        {
            if (await _routes.GetByOwningContentAsync(node, ct) is { Count: > 0 } published)
                return published.Any(r => ThemeSelectionPaths.IsAdminSide(r.Pattern));
            if (_pages == null || await _pages.GetCurrentDraftAsync(node, ct) is not { } draft)
                return false;
            if (node == pageNodeId && await HasExplicitAdminRouteAsync(draft, ct))
                return true;
            // Below a parent the URL is the parent's plus the slug, so the parent decides.
            if (draft.Version.TargetOf(PageModel.ParentRelation) is not { } parent)
                return ThemeSelectionPaths.IsAdminSide("/" + draft.Version.Slug.TrimStart('/'));
            node = parent;
        }
        return false;
    }

    private async Task<bool> HasExplicitAdminRouteAsync(PageDTO draft, CancellationToken ct)
    {
        if (_routeItems == null)
            return false;
        foreach (var routeId in draft.Version.TargetsOf(PageModel.RouteRelation))
        {
            if (await _routeItems.GetCurrentDraftAsync(routeId, ct) is { Mode: RouteMode.Explicit } route
                && ThemeSelectionPaths.IsAdminSide("/" + route.Pattern.TrimStart('/')))
                return true;
        }
        return false;
    }
}
