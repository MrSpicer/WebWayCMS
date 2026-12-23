using System.Collections.Concurrent;

using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;

using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Data.Services.Themes;
using WebWayCMS.Services.Themes;
using WebWayCMS.ViewComponents;

namespace WebWayCMS;

/// <summary>
/// Opens the site's theme for the request: the admin theme on <c>/wadmin</c> and the admin's own MVC routes, the public
/// theme everywhere else (account pages included). The choice is ambient for the whole request.
/// </summary>
public sealed class ThemeSelectionMiddleware
{
    private static readonly ConcurrentDictionary<(Guid SiteId, string Theme), byte> Warned = new();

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

    internal static bool IsAdminSide(string? path)
    {
        path ??= string.Empty;
        return AdminPathPrefix.Matches(path)
               || path.Equals("/api", StringComparison.OrdinalIgnoreCase)
               || path.StartsWith("/api/", StringComparison.OrdinalIgnoreCase);
    }

    private string? ResolveTheme(Guid siteId, bool admin)
    {
        var name = admin ? _registry.ThemesOf(siteId)?.AdminTheme : _registry.ThemesOf(siteId)?.PublicTheme;
        if (string.IsNullOrWhiteSpace(name))
            return null;

        var installed = _catalog.Find(name);
        if (installed != null && (admin ? installed.SupportsAdmin : installed.SupportsPublic))
            return installed.Name;

        if (Warned.TryAdd((siteId, name), 0))
        {
            Serilog.Log.ForContext<ThemeSelectionMiddleware>().Warning(
                "Site {SiteId} names theme '{Theme}' for the {Side} side, but it is not installed or does not support that side; rendering without a theme.",
                siteId, name, admin ? "admin" : "public");
        }
        return null;
    }
}
