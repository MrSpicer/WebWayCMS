namespace WebWayCMS.Mcp;

/// <summary>One site, as reported by <c>list_sites</c>.</summary>
/// <param name="IsCurrent">True for the site this request reads and writes.</param>
/// <param name="Hostnames">Lowercase host names, the primary one first.</param>
/// <param name="DefaultPageLayoutNodeId">The site's default page layout node (<c>pagelayouts</c>), or null.</param>
/// <param name="Cultures">The site's enabled cultures, the default first.</param>
/// <param name="HostnameKinds">What each host name serves: <c>Public</c> (never the admin, sign-in or MCP), <c>Admin</c> or <c>Both</c>.</param>
public sealed record McpSiteInfo(
    Guid Id,
    string Name,
    bool IsDefault,
    bool IsCurrent,
    IReadOnlyList<string> Hostnames,
    Guid? DefaultPageLayoutNodeId = null,
    IReadOnlyList<McpSiteCulture>? Cultures = null,
    IReadOnlyDictionary<string, string>? HostnameKinds = null,
    string? PublicTheme = null,
    string? AdminTheme = null);
