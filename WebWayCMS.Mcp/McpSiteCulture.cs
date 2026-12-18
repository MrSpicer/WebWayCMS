namespace WebWayCMS.Mcp;

/// <summary>One culture a site enables, as reported by <c>list_sites</c>.</summary>
/// <param name="Culture">The normalized BCP 47 tag.</param>
/// <param name="IsDefault">True for the site's default culture (its variant is <c>""</c>, used with no URL prefix).</param>
/// <param name="IsPublic">False for an admin-only language: usable in the admin, but no visitor URLs or <c>hreflang</c>.</param>
public sealed record McpSiteCulture(string Culture, bool IsDefault, bool IsPublic);
