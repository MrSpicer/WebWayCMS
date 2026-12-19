namespace WebWayCMS.Data.Models;

/// <summary>
/// A host name bound to a site (lowercase, unique across all sites): a request for it shows that site.
/// </summary>
public record SiteHostnameDTO
{
    /// <summary>The longest <see cref="Hostname"/> (a DNS name's limit).</summary>
    public const int HostnameMaxLength = 253;

    public Guid Id { get; set; }

    public Guid SiteId { get; set; }

    public string Hostname { get; set; } = string.Empty;

    /// <summary>The host name the site's absolute links will use.</summary>
    public bool IsPrimary { get; set; }

    /// <summary>Whether the name serves the public site, the admin, or both.</summary>
    public SiteHostnameKind Kind { get; set; }
}
