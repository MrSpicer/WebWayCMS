using Microsoft.EntityFrameworkCore;
using WebWayCMS.Data.DbContexts;

namespace WebWayCMS.Data.Services.Tenancy;

/// <inheritdoc cref="IScopedTenantConnectionResolver"/>
public sealed class ScopedTenantConnectionResolver : IScopedTenantConnectionResolver
{
    private readonly CatalogDbContext _catalog;
    private readonly string _main;

    public ScopedTenantConnectionResolver(CatalogDbContext catalog, ITenantConnectionResolver main)
    {
        _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
        _main = main?.MainConnectionString ?? throw new ArgumentNullException(nameof(main));
    }

    public string Resolve(Guid? tenantId)
    {
        if (tenantId is not { } id || id == TenantDefaults.DefaultTenantId)
            return _main;
        var tenant = _catalog.Tenants.AsNoTracking().FirstOrDefault(t => t.Id == id);
        return tenant is { IsDefault: false, ConnectionString: { Length: > 0 } cs } ? cs : _main;
    }
}
