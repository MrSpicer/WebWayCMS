using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;

using WebWayCMS.Attributes;
using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Data.Services.Themes;

namespace WebWayCMS.Services.Themes;

public sealed class ThemeViewDiscovery : IThemeViewDiscovery
{
    private readonly IViewDiscoveryService _discovery;
    private readonly IThemeContext _themes;
    private readonly ISiteContext? _siteContext;
    private readonly ISiteRegistry? _registry;
    private readonly IThemeCatalog? _catalog;
    private readonly IHttpContextAccessor? _httpContextAccessor;
    private readonly ThemesOptions? _options;

    public ThemeViewDiscovery(
        IViewDiscoveryService discovery,
        IThemeContext themes,
        ISiteContext? siteContext = null,
        ISiteRegistry? registry = null,
        IThemeCatalog? catalog = null,
        IHttpContextAccessor? httpContextAccessor = null,
        IOptions<ThemesOptions>? options = null)
    {
        _discovery = discovery ?? throw new ArgumentNullException(nameof(discovery));
        _themes = themes ?? throw new ArgumentNullException(nameof(themes));
        _siteContext = siteContext;
        _registry = registry;
        _catalog = catalog;
        _httpContextAccessor = httpContextAccessor;
        _options = options?.Value;
    }

    public IReadOnlyList<ThemeViewOption> GetAvailableViews(string componentName, WidgetRenderMode mode)
        => Options(_discovery.GetAvailableViews(componentName, mode),
            () => _discovery.GetAvailableViews(componentName, mode));

    public IReadOnlyList<ThemeViewOption> GetControllerViews(string controllerName)
        => Options(_discovery.GetControllerViews(controllerName),
            () => _discovery.GetControllerViews(controllerName));

    public IReadOnlyList<ThemeViewOption> GetLayouts()
        => Options(_discovery.GetLayouts(), () => _discovery.GetLayouts());

    public bool IsLayoutMissingFromPublicTheme(string layoutName)
    {
        if (string.IsNullOrWhiteSpace(layoutName))
            return false;
        var theme = ResolveTheme(PublicTheme(), admin: false);
        using (_themes.Use(theme))
            return !_discovery.GetLayouts().Contains(layoutName, StringComparer.OrdinalIgnoreCase);
    }

    private IReadOnlyList<ThemeViewOption> Options(IReadOnlyList<string> current, Func<IReadOnlyList<string>> reread)
    {
        if (PageThemeRequest.TryGet(_httpContextAccessor?.HttpContext, out var pageTheme))
            return WithPageTheme(pageTheme, reread);
        if (_themes.IsPageSpecific)
            return current.Select(v => new ThemeViewOption(v, v)).ToList();

        var baseValues = WithTheme(null, reread);
        var baseSet = baseValues.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var themeValues = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        foreach (var theme in ActiveThemes())
        {
            foreach (var value in WithTheme(theme, reread))
            {
                if (baseSet.Contains(value))
                    continue;
                if (!themeValues.TryGetValue(value, out var names))
                    themeValues[value] = names = new List<string>();
                if (!names.Contains(theme, StringComparer.OrdinalIgnoreCase))
                    names.Add(theme);
            }
        }

        var options = baseValues.Select(v => new ThemeViewOption(v, v)).ToList();
        options.AddRange(themeValues
            .OrderBy(p => p.Key, StringComparer.OrdinalIgnoreCase)
            .Select(p => new ThemeViewOption(p.Key, $"{p.Key} ({string.Join(", ", p.Value)})")));
        return options;
    }

    private IReadOnlyList<string> WithTheme(string? theme, Func<IReadOnlyList<string>> read)
    {
        using (_themes.Use(theme))
            return read();
    }

    private IReadOnlyList<ThemeViewOption> WithPageTheme(string? theme, Func<IReadOnlyList<string>> read)
    {
        using (_themes.UseForPage(theme))
            return read().Select(v => new ThemeViewOption(v, v)).ToList();
    }

    private IReadOnlyList<string> ActiveThemes()
    {
        if (_siteContext?.SiteId is not { } siteId || _registry?.ThemesOf(siteId) is not { } themes)
            return [];
        var result = new List<string>();
        foreach (var (name, admin) in new[] { (themes.PublicTheme, false), (themes.AdminTheme, true) })
        {
            if (string.IsNullOrWhiteSpace(name))
                continue;
            var resolved = ResolveTheme(name, admin);
            if (resolved != null && !result.Contains(resolved, StringComparer.OrdinalIgnoreCase))
                result.Add(resolved);
        }
        return result;
    }

    private string? PublicTheme()
        => _siteContext?.SiteId is { } siteId ? _registry?.ThemesOf(siteId)?.PublicTheme : null;

    private string? ResolveTheme(string? name, bool admin)
    {
        // A side whose themes are turned off (Themes:Ignore) renders without one, so nothing of it is offered.
        if (string.IsNullOrWhiteSpace(name) || _options?.Ignores(admin) == true)
            return null;
        if (_catalog == null)
            return name;
        var installed = _catalog.Find(name);
        if (installed == null || (admin ? !installed.SupportsAdmin : !installed.SupportsPublic))
            return null;
        return installed.Name;
    }
}
