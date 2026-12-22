namespace WebWayCMS.Mcp;

/// <summary>A permission in the catalogue: a content action (applies to a target) or a named permission (has none).</summary>
public sealed record McpPermissionInfo(string Key, string Name, string Kind, string? Module);
