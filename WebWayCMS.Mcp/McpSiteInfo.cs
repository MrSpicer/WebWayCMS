namespace WebWayCMS.Mcp;

/// <summary>One site, as reported by <c>list_sites</c>.</summary>
/// <param name="IsCurrent">True for the site this request reads and writes.</param>
/// <param name="Hostnames">Lowercase host names, the primary one first.</param>
public sealed record McpSiteInfo(Guid Id, string Name, bool IsDefault, bool IsCurrent, IReadOnlyList<string> Hostnames);
