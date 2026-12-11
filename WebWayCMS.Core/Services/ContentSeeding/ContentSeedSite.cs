namespace WebWayCMS.Services.ContentSeeding;

/// <summary>
/// A seed document's <c>site</c> block: the site the installation's content belongs to. It is applied at boot, in
/// both deployment modes and before any content, by the site step (not by the content seeder): with no default site
/// yet it becomes the default site, under this id; an existing default site with this id takes its name and host
/// names. One site is supported, so only the first declared id (in source-name order) counts.
/// </summary>
public sealed class ContentSeedSite
{
    public Guid Id { get; set; }

    public string? Name { get; set; }

    /// <summary>Host names (e.g. <c>www.example.com</c>), the first one primary. Stored for per-host resolution.</summary>
    public List<string>? Hostnames { get; set; }
}
