using Microsoft.Extensions.Options;

using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Data.Services.Themes;
using WebWayCMS.Services.Themes;

namespace WebWayCMS.Startup;

internal sealed class PageThemeResolver : IPageThemeResolver
{
    private readonly ISiteContext _siteContext;
    private readonly ISiteRegistry _registry;
    private readonly IThemeCatalog _catalog;
    private readonly ICMSRouteService _routes;
    private readonly ThemesOptions _options;

    public PageThemeResolver(
        ISiteContext siteContext,
        ISiteRegistry registry,
        IThemeCatalog catalog,
        ICMSRouteService routes,
        IOptions<ThemesOptions> options)
    {
        _siteContext = siteContext ?? throw new ArgumentNullException(nameof(siteContext));
        _registry = registry ?? throw new ArgumentNullException(nameof(registry));
        _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
        _routes = routes ?? throw new ArgumentNullException(nameof(routes));
        _options = (options ?? throw new ArgumentNullException(nameof(options))).Value;
    }

    public async Task<string?> ResolvePageThemeAsync(Guid? pageNodeId, bool isLayout = false, CancellationToken ct = default)
    {
        if (_siteContext.SiteId is not { } siteId || _registry.ThemesOf(siteId) is not { } themes)
            return null;
        var admin = !isLayout && pageNodeId is { } id
            && (await _routes.GetByOwningContentAsync(id, ct) ?? []).Any(r => ThemeSelectionPaths.IsAdminSide(r.Pattern));
        if (_options.Ignores(admin))
            return null;
        return ResolveTheme(admin ? themes.AdminTheme : themes.PublicTheme, admin);
    }

    private string? ResolveTheme(string? name, bool admin)
    {
        if (string.IsNullOrWhiteSpace(name))
            return null;
        var installed = _catalog.Find(name);
        return installed != null && (admin ? installed.SupportsAdmin : installed.SupportsPublic) ? installed.Name : null;
    }
}
