namespace WebWayCMS.Data.Models;

/// <summary>Where a recorded content change (<see cref="ContentActivityDTO"/>) came from.</summary>
public enum ContentActivitySource
{
    /// <summary>Neither the admin UI nor MCP (e.g. a host's own code on a signed-in request).</summary>
    Other = 0,

    /// <summary>A signed-in admin request (cookie session).</summary>
    Admin = 1,

    /// <summary>An MCP call (personal access token).</summary>
    Mcp = 2
}
