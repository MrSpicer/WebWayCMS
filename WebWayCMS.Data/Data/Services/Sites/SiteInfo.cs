using WebWayCMS.Data.Models;

namespace WebWayCMS.Data.Services.Sites;

/// <summary>A site as listed by <see cref="ISiteService.ListAsync"/>.</summary>
/// <param name="Hostnames">Lowercase host names, the primary one first.</param>
/// <param name="DefaultPageLayoutNodeId">The site's default page layout node, or null.</param>
/// <param name="Cultures">The enabled cultures, the default first, when the caller loaded them.</param>
public sealed record SiteInfo(
    Guid Id,
    string Name,
    bool IsDefault,
    IReadOnlyList<string> Hostnames,
    Guid? DefaultPageLayoutNodeId = null,
    IReadOnlyList<SiteCultureInfo>? Cultures = null,
    Guid TenantId = default)
{
    /// <summary>What each host name serves, when the caller loaded it.</summary>
    public IReadOnlyDictionary<string, SiteHostnameKind>? HostnameKinds { get; init; }

    /// <summary>The installed theme for the public site, or null for no theme.</summary>
    public string? PublicTheme { get; init; }

    /// <summary>The installed theme for the admin, or null for no theme.</summary>
    public string? AdminTheme { get; init; }
}
