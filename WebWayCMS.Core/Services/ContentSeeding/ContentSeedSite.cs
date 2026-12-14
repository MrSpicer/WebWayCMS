namespace WebWayCMS.Services.ContentSeeding;

/// <summary>
/// A seed document's <c>site</c> block: the site the installation's content belongs to. It is applied at boot, in
/// both deployment modes and before any content, by the site step (not by the content seeder): with no default site
/// yet it becomes the default site, under this id; an existing default site with this id takes its name and host
/// names. One site is supported, so only the first declared id (in source-name order) counts. Its
/// <see cref="DefaultPageLayout"/> is applied by the content seeder, which can resolve <c>@seed:</c> references.
/// </summary>
public sealed class ContentSeedSite
{
    public Guid Id { get; set; }

    public string? Name { get; set; }

    /// <summary>Host names (e.g. <c>www.example.com</c>), the first one primary. Stored for per-host resolution.</summary>
    public List<string>? Hostnames { get; set; }

    /// <summary>
    /// The languages the site enables, the default one marked. The default culture's variant is <c>""</c>; every other
    /// culture is a URL prefix. None declared leaves the existing cultures alone. Enabling a culture that is already
    /// the first segment of a route is refused with a warning.
    /// </summary>
    public List<ContentSeedCulture>? Cultures { get; set; }

    /// <summary>
    /// The site's default page layout (a <c>pagelayouts</c> node id or an <c>@seed:{guid}</c> reference): what a page
    /// that picks none renders in. Applied by the content seeder after its items (admin mode), on every boot, so the
    /// seed owns it; none declared leaves the site without a default.
    /// </summary>
    public string? DefaultPageLayout { get; set; }
}
