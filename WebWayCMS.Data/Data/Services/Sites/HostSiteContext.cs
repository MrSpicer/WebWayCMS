using Microsoft.AspNetCore.Http;

namespace WebWayCMS.Data.Services.Sites;

/// <summary>
/// The current site: the open <see cref="ISiteScope"/>'s, else the one the request's host name shows. Work with
/// neither fails closed, so a background task can never write into a site it did not name.
/// </summary>
public sealed class HostSiteContext : ISiteContext
{
    internal const string NoSiteError =
        "No site is set: work outside a request must open an ISiteScope (Use(siteId), or UseNoSite() when it belongs to no site).";

    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly ISiteResolver _resolver;
    private readonly ISiteScope _scope;
    private readonly ISiteRegistry _registry;

    public HostSiteContext(
        IHttpContextAccessor httpContextAccessor, ISiteResolver resolver, ISiteScope scope, ISiteRegistry registry)
    {
        _httpContextAccessor = httpContextAccessor ?? throw new ArgumentNullException(nameof(httpContextAccessor));
        _resolver = resolver ?? throw new ArgumentNullException(nameof(resolver));
        _scope = scope ?? throw new ArgumentNullException(nameof(scope));
        _registry = registry ?? throw new ArgumentNullException(nameof(registry));
    }

    public Guid? SiteId
    {
        get
        {
            if (_scope.IsOpen)
                return _scope.SiteId;
            return _httpContextAccessor.HttpContext is { } context
                ? _resolver.Resolve(context).SiteId
                : throw new InvalidOperationException(NoSiteError);
        }
    }

    public IReadOnlyList<SiteCultureInfo> Cultures => _registry.CulturesOf(SiteId);
}
