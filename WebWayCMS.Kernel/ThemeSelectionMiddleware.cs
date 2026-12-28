using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;

using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Data.Services.Themes;
using WebWayCMS.Services.Themes;
using WebWayCMS.Startup;

namespace WebWayCMS;

/// <summary>
/// Opens the site's theme for the request: the admin theme on <c>/wadmin</c> and the admin's own MVC routes, the public
/// theme everywhere else (account pages included). The choice is ambient for the whole request.
/// </summary>
public sealed class ThemeSelectionMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ISiteResolver _resolver;
    private readonly ISiteRegistry _registry;
    private readonly IThemeCatalog _catalog;
    private readonly IThemeContext _themes;
    private readonly ThemesOptions _options;

    public ThemeSelectionMiddleware(
        RequestDelegate next,
        ISiteResolver resolver,
        ISiteRegistry registry,
        IThemeCatalog catalog,
        IThemeContext themes,
        IOptions<ThemesOptions> options)
    {
        _next = next ?? throw new ArgumentNullException(nameof(next));
        _resolver = resolver ?? throw new ArgumentNullException(nameof(resolver));
        _registry = registry ?? throw new ArgumentNullException(nameof(registry));
        _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
        _themes = themes ?? throw new ArgumentNullException(nameof(themes));
        _options = (options ?? throw new ArgumentNullException(nameof(options))).Value;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        var siteId = _resolver.Resolve(context).SiteId;
        if (siteId is not { } id)
        {
            await _next(context);
            return;
        }

        var admin = IsAdminSide(context.Request.Path.Value);
        var theme = _options.Ignores(admin) ? null : ResolveTheme(id, admin);
        using var scope = _themes.Use(theme);
        await _next(context);
    }

    internal static bool IsAdminSide(string? path) => ThemeSelectionPaths.IsAdminSide(path);

    private string? ResolveTheme(Guid siteId, bool admin)
    {
        var themes = _registry.ThemesOf(siteId);
        return SiteThemeResolution.Resolve(_catalog, siteId, admin ? themes?.AdminTheme : themes?.PublicTheme, admin);
    }
}
