using Microsoft.AspNetCore.Authorization;

namespace WebWayCMS.Accounts.Tokens;

/// <summary>An API token restricted to listed sites is refused on another site's host.</summary>
public sealed class ApiTokenSiteRequirement : IAuthorizationRequirement
{
    /// <summary>For an endpoint that also takes a cookie: a caller without a token meets it. Off, a caller must have one.</summary>
    public bool AllowWithoutToken { get; init; }
}
