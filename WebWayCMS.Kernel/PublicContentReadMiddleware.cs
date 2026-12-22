using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;

using WebWayCMS.Data.Services.Permissions;
using WebWayCMS.Routing;

namespace WebWayCMS;

/// <summary>
/// Checks the public site's content reads against the visitor's rights (<see cref="IContentPermissionFilters.UsePublic"/>):
/// every request but the admin's (<see cref="AdminPathOptions"/>), the draft preview included. A page the visitor may not
/// view is not found; an anonymous visitor is asked to sign in instead, when the host has a sign-in (a default challenge
/// scheme), and comes back after it.
/// </summary>
public sealed class PublicContentReadMiddleware
{
    private readonly RequestDelegate _next;
    private readonly AdminPathOptions _adminPaths;

    public PublicContentReadMiddleware(RequestDelegate next, IOptions<AdminPathOptions> adminPaths)
    {
        _next = next ?? throw new ArgumentNullException(nameof(next));
        _adminPaths = (adminPaths ?? throw new ArgumentNullException(nameof(adminPaths))).Value;
    }

    public async Task InvokeAsync(HttpContext context, IContentPermissionFilters filters)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(filters);

        if (_adminPaths.Covers(context.Request.Path.Value) && !context.Request.Path.StartsWithSegments(PreviewConstants.PathPrefix))
        {
            await _next(context);
            return;
        }

        using (filters.UsePublic())
            await _next(context);

        if (context.Items.ContainsKey(CMSRouteTransformer.RefusedPageItemKey)
            && context.Response.StatusCode == StatusCodes.Status404NotFound
            && !context.Response.HasStarted
            && context.User.Identity?.IsAuthenticated != true
            && context.RequestServices.GetService(typeof(IAuthenticationSchemeProvider)) is IAuthenticationSchemeProvider schemes
            && await schemes.GetDefaultChallengeSchemeAsync() != null)
            await context.ChallengeAsync();
    }
}
