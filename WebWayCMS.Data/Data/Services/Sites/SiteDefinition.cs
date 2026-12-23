using WebWayCMS.Data.Models;

namespace WebWayCMS.Data.Services.Sites;

/// <summary>A site as declared by configuration or content (a content seed's <c>site</c> block).</summary>
/// <param name="Id">The site's id; a declaration without one is ignored.</param>
/// <param name="Name">The site's name; blank keeps the existing name (or a generated one for a new site).</param>
/// <param name="Hostnames">The site's host names, the first one primary.</param>
/// <param name="Source">Where it was declared, for log messages.</param>
public sealed record SiteDefinition(Guid Id, string? Name, IReadOnlyList<string> Hostnames, string Source)
{
    /// <summary>
    /// The languages the declaration enables. Empty means the declaration does not mention cultures (the existing
    /// ones are left alone); one entry is the default (<see cref="SiteCultureDefinition.IsDefault"/>).
    /// </summary>
    public IReadOnlyList<SiteCultureDefinition> Cultures { get; init; } = [];

    /// <summary>Marks the default site explicitly; with none marked, the first declared site is it.</summary>
    public bool IsDefault { get; init; }

    /// <summary>What each of <see cref="Hostnames"/> serves, by the name as declared; a name not listed is <see cref="SiteHostnameKind.Both"/>.</summary>
    public IReadOnlyDictionary<string, SiteHostnameKind> HostnameKinds { get; init; } = new Dictionary<string, SiteHostnameKind>();

    /// <summary>Per-site settings declared in the seed block (non-secret keys only).</summary>
    public IReadOnlyDictionary<string, string> Settings { get; init; } = new Dictionary<string, string>();

    /// <summary>The tenant the site belongs to; null keeps the default tenant (or the existing one).</summary>
    public Guid? TenantId { get; init; }

    /// <summary>The public theme named by the seed; applied only while the site's stored value is null.</summary>
    public string? PublicTheme { get; init; }

    /// <summary>The admin theme named by the seed; applied only while the site's stored value is null.</summary>
    public string? AdminTheme { get; init; }
}
