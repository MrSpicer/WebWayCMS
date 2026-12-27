using System.Security.Claims;

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.Permissions;
using WebWayCMS.Data.Services.Sites;

namespace WebWayCMS.Accounts.Tokens;

/// <summary>Refuses (403) a site-restricted API token on another site's host; unrestricted tokens and matching sites pass.</summary>
public sealed class ApiTokenSiteAuthorizationHandler : AuthorizationHandler<ApiTokenSiteRequirement>
{
    protected override async Task HandleRequirementAsync(
        AuthorizationHandlerContext context, ApiTokenSiteRequirement requirement)
    {
        if (context.Resource is not HttpContext http)
            return;
        var raw = http.User.FindFirstValue(PermissionSubject.TokenIdClaim);
        if (raw == null && requirement.AllowWithoutToken)
            context.Succeed(requirement);
        if (!Guid.TryParse(raw, out var tokenId))
            return;
        var tokens = http.RequestServices.GetService<IApiTokenService>();
        if (tokens == null)
            return;
        var site = SiteResolution.Of(http)?.SiteId
            ?? http.RequestServices.GetService<ISiteContext>()?.SiteId;
        if (await tokens.IsAllowedOnSiteAsync(tokenId, site, http.RequestAborted))
            context.Succeed(requirement);
    }
}
