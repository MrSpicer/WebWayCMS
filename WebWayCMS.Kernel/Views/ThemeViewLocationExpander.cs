using Microsoft.AspNetCore.Mvc.Razor;

using WebWayCMS.Services.Themes;

namespace WebWayCMS.Views;

internal sealed class ThemeViewLocationExpander : IViewLocationExpander
{
    internal const string ThemeKey = "theme";

    public void PopulateValues(ViewLocationExpanderContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        context.Values[ThemeKey] = ThemeContext.Ambient;
    }

    public IEnumerable<string> ExpandViewLocations(ViewLocationExpanderContext context, IEnumerable<string> viewLocations)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(viewLocations);

        var theme = context.Values.TryGetValue(ThemeKey, out var value) ? value : null;
        if (string.IsNullOrWhiteSpace(theme))
            return viewLocations;

        var prefix = $"/Themes/{theme}";
        return viewLocations.SelectMany(location => new[] { ThemeLocation(prefix, location), location });
    }

    private static string ThemeLocation(string prefix, string location)
        => location.StartsWith("~/", StringComparison.Ordinal) ? prefix + location[1..] : prefix + location;
}
