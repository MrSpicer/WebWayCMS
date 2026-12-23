namespace WebWayCMS.Services.ContentSeeding;

/// <summary>
/// A seed document's <c>site</c> block: the site the document's content belongs to. It is applied at boot, in
/// both deployment modes and before any content, by the site step (not by the content seeder), which creates the site
/// under this id or gives an existing one its name, host names and languages. Several documents may declare sites: the one
/// marked <see cref="Default"/>, else the first (in source-name order), is the default site. A document that only adds
/// content to a site declared elsewhere names it by <see cref="Id"/> alone. The site's
/// <see cref="DefaultPageLayout"/> is applied by the content seeder, which can resolve <c>@seed:</c> references.
/// </summary>
public sealed class ContentSeedSite
{
    public Guid Id { get; set; }

    public string? Name { get; set; }

    /// <summary>Marks the default site: what an unknown host name shows. Without one marked, the first declared site is it.</summary>
    public bool Default { get; set; }

    /// <summary>
    /// Host names (e.g. <c>www.example.com</c>), the first one primary: a request for one shows this site. Each is a
    /// string, or an object that also says what it serves (<see cref="ContentSeedHostname"/>).
    /// </summary>
    public List<ContentSeedHostname>? Hostnames { get; set; }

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

    /// <summary>
    /// The site's public theme (an installed theme name). Applied only while the site's stored value is null, so a
    /// restart never replaces a theme an administrator chose.
    /// </summary>
    public string? PublicTheme { get; set; }

    /// <summary>
    /// The site's admin theme (an installed theme name). Applied only while the site's stored value is null.
    /// </summary>
    public string? AdminTheme { get; set; }

    /// <summary>The tenant the site belongs to (null/empty: the default tenant).</summary>
    public Guid? Tenant { get; set; }

    /// <summary>Per-site settings stored in the layered settings table. Secret keys are refused.</summary>
    public Dictionary<string, string>? Settings { get; set; }
}
