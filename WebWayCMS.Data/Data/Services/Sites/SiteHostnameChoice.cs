using WebWayCMS.Data.Models;

namespace WebWayCMS.Data.Services.Sites;

/// <summary>Which of a site's host names its links use: the primary one first, then by name.</summary>
internal static class SiteHostnameChoice
{
    /// <summary>See <see cref="ISiteRegistry.PrimaryHostname"/>.</summary>
    public static string? Primary(IEnumerable<SiteHostnameDTO> hostnames) => Ordered(hostnames).FirstOrDefault()?.Hostname;

    /// <summary>See <see cref="ISiteRegistry.PublicHostname"/>.</summary>
    public static string? Public(IEnumerable<SiteHostnameDTO> hostnames)
        => Ordered(hostnames).FirstOrDefault(h => h.Kind != SiteHostnameKind.Admin)?.Hostname;

    /// <summary>See <see cref="ISiteRegistry.AdminHostname"/>.</summary>
    public static string? Admin(IEnumerable<SiteHostnameDTO> hostnames)
    {
        var ordered = Ordered(hostnames).ToList();
        return ordered.All(h => h.Kind == SiteHostnameKind.Both)
            ? null
            : (ordered.Find(h => h.Kind == SiteHostnameKind.Admin) ?? ordered.Find(h => h.Kind == SiteHostnameKind.Both))?.Hostname;
    }

    private static IEnumerable<SiteHostnameDTO> Ordered(IEnumerable<SiteHostnameDTO> hostnames)
        => hostnames.OrderByDescending(h => h.IsPrimary).ThenBy(h => h.Hostname, StringComparer.Ordinal);
}
