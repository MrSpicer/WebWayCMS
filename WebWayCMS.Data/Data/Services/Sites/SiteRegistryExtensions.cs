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

    /// <summary>
    /// The sites work outside a request runs in on this host: those of an active tenant (<see cref="IsTenantActive"/>) that
    /// it serves (<see cref="TenancyOptions.Served"/> names the site or its tenant; empty is everything). Default first.
    /// </summary>
    public static IReadOnlyList<Guid> ServedSites(this ISiteRegistry sites, TenancyOptions tenancy)
    {
        ArgumentNullException.ThrowIfNull(sites);
        ArgumentNullException.ThrowIfNull(tenancy);
        var served = tenancy.Served.Select(s => Guid.TryParse(s, out var id) ? id : Guid.Empty).ToHashSet();
        return sites.SiteIds
            .Where(sites.IsTenantActive)
            .Where(site => served.Count == 0 || served.Contains(site)
                           || (sites.TenantOfSite(site) is { } tenant && served.Contains(tenant)))
            .ToList();
    }

    /// <summary>
    /// The tenants whose database gets a pass of its own from work that belongs to no site: <see cref="ServedTenants"/>, or
    /// the default tenant while none is known yet.
    /// </summary>
    public static IReadOnlyList<Guid> TenantsToRun(this ISiteRegistry sites, TenancyOptions tenancy)
    {
        var tenants = sites.ServedTenants(tenancy);
        return tenants.Count > 0 || tenancy.Served.Count > 0 ? tenants : [TenantDefaults.DefaultTenantId];
    }
}
