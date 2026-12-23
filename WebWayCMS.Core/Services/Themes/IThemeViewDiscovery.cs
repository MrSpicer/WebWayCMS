using WebWayCMS.Attributes;

namespace WebWayCMS.Services.Themes;

/// <summary>
/// The view choices a picker offers: the current page theme's views when a page is known, else the base views plus
/// the views unique to each active site theme, labelled with their theme.
/// </summary>
public interface IThemeViewDiscovery
{
    IReadOnlyList<ThemeViewOption> GetAvailableViews(string componentName, WidgetRenderMode mode);

    IReadOnlyList<ThemeViewOption> GetControllerViews(string controllerName);

    IReadOnlyList<ThemeViewOption> GetLayouts();

    /// <summary>Whether the site's public theme (with the base views) lacks the named layout file.</summary>
    bool IsLayoutMissingFromPublicTheme(string layoutName);
}
