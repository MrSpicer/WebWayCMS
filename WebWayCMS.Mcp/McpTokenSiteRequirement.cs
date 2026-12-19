using Microsoft.AspNetCore.Authorization;

namespace WebWayCMS.Mcp;

/// <summary>A parameterless requirement: an MCP token restricted to listed sites is refused on another site's host.</summary>
public sealed class McpTokenSiteRequirement : IAuthorizationRequirement;
