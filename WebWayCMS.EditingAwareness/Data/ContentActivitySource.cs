namespace WebWayCMS.Data.Models;

/// <summary>Where a recorded content change (<see cref="ContentActivityDTO"/>) came from.</summary>
public enum ContentActivitySource
{
    /// <summary>None of the below (e.g. a host's own code on a signed-in request).</summary>
    Other = 0,

    /// <summary>A signed-in admin request (cookie session).</summary>
    Admin = 1,

    /// <summary>An MCP call (API token).</summary>
    Mcp = 2,

    /// <summary>A management API call by token (a call signed in by cookie is <see cref="Admin"/>).</summary>
    Api = 3
}
