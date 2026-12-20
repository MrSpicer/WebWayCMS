using WebWayCMS.Data.Services.Tenancy;

namespace WebWayCMS.Data.Services.Sites;

/// <summary>Questions every <see cref="ISiteRegistry"/> answers the same way.</summary>
public static class SiteRegistryExtensions
{
    /// <summary>
    /// Whether work may run for <paramref name="siteId"/>: false when its tenant is disabled or unavailable, so its
    /// database must not be opened. The default tenant is always active.
    /// </summary>
    public static bool IsTenantActive(this ISiteRegistry sites, Guid siteId)
    {
        ArgumentNullException.ThrowIfNull(sites);
        return sites.TenantOfSite(siteId) is not { } tenant
               || tenant == TenantDefaults.DefaultTenantId
               || sites.TenantIds.Contains(tenant);
    }
}
