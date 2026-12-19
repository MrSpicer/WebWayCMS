using System.Security.Claims;

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.Sites;

namespace WebWayCMS.Mcp;

/// <summary>Refuses (403) a site-restricted MCP token on another site's host; unrestricted tokens and matching sites pass.</summary>
public sealed class McpTokenSiteAuthorizationHandler : AuthorizationHandler<McpTokenSiteRequirement>
{
    protected override async Task HandleRequirementAsync(
        AuthorizationHandlerContext context, McpTokenSiteRequirement requirement)
    {
        if (context.Resource is not HttpContext http)
            return;
        var raw = http.User.FindFirstValue(McpTokenAuthenticationHandler.TokenIdClaimType);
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
