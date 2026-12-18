namespace WebWayCMS.Data.Services.Sites;

/// <summary>One culture a <see cref="SiteDefinition"/> enables: a BCP 47 tag and whether it is the site's default.</summary>
/// <param name="Culture">The BCP 47 tag (normalized on sync).</param>
/// <param name="IsDefault">True for the culture whose variant is the default (<c>""</c>).</param>
/// <param name="IsPublic">False for an admin-only language (no URL prefix, no <c>hreflang</c>); the default culture is always public.</param>
public sealed record SiteCultureDefinition(string Culture, bool IsDefault, bool IsPublic = true);
