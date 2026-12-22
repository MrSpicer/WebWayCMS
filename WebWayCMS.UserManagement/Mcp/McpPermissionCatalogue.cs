namespace WebWayCMS.Mcp;

/// <summary>What <c>list_permissions</c> returns: every permission, and every target a rule can name (items aside).</summary>
public sealed record McpPermissionCatalogue(IReadOnlyList<McpPermissionInfo> Permissions, IReadOnlyList<McpPermissionTarget> Targets);
