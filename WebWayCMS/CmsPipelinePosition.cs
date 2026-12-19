namespace WebWayCMS;

/// <summary>
/// Where in the request pipeline a module's step is added, in the order requests pass them. A position is a promise
/// about what has and has not run, so a module names what it needs instead of guessing an order number.
/// </summary>
public enum CmsPipelinePosition
{
    /// <summary>
    /// Signs the user in. After static files; before the output cache, which stores only anonymous responses, and
    /// before routing, where the CMS route transformer reads <c>HttpContext.User</c>.
    /// </summary>
    Authentication,

    /// <summary>The user is known; the output cache and routing have not run. For what changes how a route is resolved.</summary>
    BeforeRouting,

    /// <summary>The endpoint is known; rate limiting and authorization have not run.</summary>
    AfterRouting,

    /// <summary>Maps endpoints. Literal routes win over the CMS catch-all whatever the order.</summary>
    Endpoints,
}
