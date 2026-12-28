using System.Collections.Concurrent;

using WebWayCMS.Data.Services.Themes;

namespace WebWayCMS.Startup;

/// <summary>
/// The installed theme a site names for a side. One that is not installed, or does not support the side, is no theme, with a
/// warning once per site and name, whichever rendering asks first (a request, a draft preview or the zone editor).
/// </summary>
internal static class SiteThemeResolution
{
    private static readonly ConcurrentDictionary<(Guid SiteId, string Theme), byte> Warned = new();

    public static string? Resolve(IThemeCatalog catalog, Guid siteId, string? name, bool admin)
    {
        if (string.IsNullOrWhiteSpace(name))
            return null;

        var installed = catalog.Find(name);
        if (installed != null && (admin ? installed.SupportsAdmin : installed.SupportsPublic))
            return installed.Name;

        if (Warned.TryAdd((siteId, name), 0))
        {
            Serilog.Log.ForContext(typeof(SiteThemeResolution)).Warning(
                "Site {SiteId} names theme '{Theme}' for the {Side} side, but it is not installed or does not support that side; rendering without a theme.",
                siteId, name, admin ? "admin" : "public");
        }
        return null;
    }
}
