namespace WebWayCMS.Mcp;

/// <summary>Which side of a site uses a theme.</summary>
public sealed record McpThemeSite(Guid SiteId, string SiteName, bool Public, bool Admin);
