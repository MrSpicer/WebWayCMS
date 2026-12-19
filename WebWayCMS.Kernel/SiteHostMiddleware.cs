using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;

using WebWayCMS.Data.Services.Sites;

namespace WebWayCMS;

/// <summary>
/// Resolves the request's site from its host name, and answers 404 for what the host name does not serve: the admin
/// paths on a public name (<see cref="AdminPathOptions"/>), and everything on an unknown name when
/// <see cref="SiteOptions.UnknownHost"/> says so. Health checks answer on every name, since a probe uses an address.
/// This runs before routing, so no endpoint can be reached around it; the host name is the client's claim, so it
/// separates the admin from the public site but is not access control.
/// </summary>
public sealed class SiteHostMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ISiteResolver _resolver;
    private readonly AdminPathOptions _adminPaths;
    private readonly CmsHealthCheckOptions _health;
    private readonly ISiteRegistry? _sites;

    public SiteHostMiddleware(
        RequestDelegate next, ISiteResolver resolver, IOptions<AdminPathOptions> adminPaths, IOptions<CmsHealthCheckOptions> health,
        ISiteRegistry? sites = null)
    {
        _next = next ?? throw new ArgumentNullException(nameof(next));
        _resolver = resolver ?? throw new ArgumentNullException(nameof(resolver));
        _adminPaths = (adminPaths ?? throw new ArgumentNullException(nameof(adminPaths))).Value;
        _health = (health ?? throw new ArgumentNullException(nameof(health))).Value;
        _sites = sites;
    }

    public Task InvokeAsync(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        var path = context.Request.Path.Value;
        if (_health.IsHealthPath(path))
            return _next(context);

        var site = _resolver.Resolve(context);
        if (!site.IsRefused && site.SiteId is { } siteId
            && _sites?.TenantOfSite(siteId) is { } tenant
            && !_sites.TenantIds.Contains(tenant))
        {
            context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
            return Task.CompletedTask;
        }
        if (site.IsRefused || (!site.ServesAdmin && _adminPaths.Covers(path)))
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            return Task.CompletedTask;
        }

        return _next(context);
    }
}
