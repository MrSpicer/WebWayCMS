namespace WebWayCMS.Mcp;

/// <summary>The named permissions of the MCP module. Their keys are stored in rules: never change one.</summary>
public static class McpPermissions
{
    /// <summary>Call the MCP endpoint with a personal access token.</summary>
    public const string Use = "mcp.use";

    internal static void Declare(IWebWayCmsBuilder cms) => cms.AddPermission(Use, "Use MCP", "Mcp");
}
