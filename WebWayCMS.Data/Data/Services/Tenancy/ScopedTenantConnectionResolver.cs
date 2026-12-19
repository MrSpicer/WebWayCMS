using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

using WebWayCMS.Data.DbContexts;

namespace WebWayCMS.Data.Services.Tenancy;

/// <inheritdoc cref="IScopedTenantConnectionResolver"/>
public sealed class ScopedTenantConnectionResolver : IScopedTenantConnectionResolver
{
    private readonly CatalogDbContext _catalog;
    private readonly string _main;
    private readonly IDataProtectionProvider? _dataProtection;

    public ScopedTenantConnectionResolver(CatalogDbContext catalog, ITenantConnectionResolver main,
        IDataProtectionProvider? dataProtection = null, IOptions<WebWayCMS.TenancyOptions>? tenancy = null)
    {
        _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
        _main = main?.MainConnectionString ?? throw new ArgumentNullException(nameof(main));
        _dataProtection = dataProtection;
    }

    public string Resolve(Guid? tenantId)
    {
        if (tenantId is not { } id || id == TenantDefaults.DefaultTenantId)
            return _main;
        var tenant = _catalog.Tenants.AsNoTracking().FirstOrDefault(t => t.Id == id);
        return tenant is { IsDefault: false, ConnectionString: { Length: > 0 } cs }
            ? TenantConnectionSecret.Unprotect(_dataProtection, cs) : _main;
    }
}
