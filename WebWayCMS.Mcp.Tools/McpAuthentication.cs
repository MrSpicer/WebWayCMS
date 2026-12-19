namespace WebWayCMS.Mcp;

/// <summary>How an MCP call is told from a signed-in browser, for modules that don't reference the MCP server.</summary>
public static class McpAuthentication
{
    /// <summary>The authentication scheme, and the identity's authentication type, of a personal access token.</summary>
    public const string SchemeName = "McpToken";
}
