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

    /// <summary>
    /// The active tenants this host serves (<see cref="TenancyOptions.Served"/> names tenants and sites; empty is
    /// everything).
    /// </summary>
    public static IReadOnlyList<Guid> ServedTenants(this ISiteRegistry sites, TenancyOptions tenancy)
    {
        ArgumentNullException.ThrowIfNull(sites);
        ArgumentNullException.ThrowIfNull(tenancy);
        var served = tenancy.Served.Select(s => Guid.TryParse(s, out var id) ? id : Guid.Empty).ToHashSet();
        return served.Count == 0
            ? sites.TenantIds
            : sites.TenantIds.Where(t => served.Contains(t) || sites.SiteIdsOfTenant(t).Any(served.Contains)).ToList();
    }
}
