using Microsoft.AspNetCore.Http;

using WebWayCMS.Data.Services.Sites;

namespace WebWayCMS.Data.Services.Tenancy;

/// <inheritdoc cref="ITenantContext"/>
public sealed class TenantContext : ITenantContext
{
    private readonly ISiteContext _siteContext;
    private readonly ISiteScope _scope;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly ISiteRegistry _sites;

    public TenantContext(ISiteContext siteContext, ISiteScope scope, IHttpContextAccessor httpContextAccessor, ISiteRegistry sites)
    {
        _siteContext = siteContext ?? throw new ArgumentNullException(nameof(siteContext));
        _scope = scope ?? throw new ArgumentNullException(nameof(scope));
        _httpContextAccessor = httpContextAccessor ?? throw new ArgumentNullException(nameof(httpContextAccessor));
        _sites = sites ?? throw new ArgumentNullException(nameof(sites));
    }

    public Guid? TenantId
    {
        get
        {
            if (TenantOverrideScope.TenantId is { } overridden)
                return overridden;
            var site = CurrentSiteId();
            return site is { } siteId
                ? _sites.TenantOfSite(siteId) ?? TenantDefaults.DefaultTenantId
                : TenantDefaults.DefaultTenantId;
        }
    }

    [System.Diagnostics.CodeAnalysis.ExcludeFromCodeCoverage]
    public bool IsDefault => TenantId == TenantDefaults.DefaultTenantId;

    private Guid? CurrentSiteId()
    {
        if (_scope.IsOpen)
            return _scope.SiteId;
        return _httpContextAccessor.HttpContext is null ? null : _siteContext.SiteId;
    }
}
