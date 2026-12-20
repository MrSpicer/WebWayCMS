using System.Diagnostics.CodeAnalysis;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

using Serilog;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Data.Services.Tenancy;

namespace WebWayCMS.Startup;

/// <summary>Migrates a tenant's database and writes its site mirror rows, marking it unavailable when any step fails.</summary>
[ExcludeFromCodeCoverage]
internal sealed class TenantProvisioner : ITenantProvisioner
{
    private readonly IServiceScopeFactory _scopes;
    private readonly CmsMigrationsContextCatalog _contexts;
    private readonly ITenantMirror? _mirror;
    private readonly ITenantDataProtection? _dataProtection;
    private readonly ISiteRegistry? _sites;
    private readonly ILogger _logger = Log.ForContext<TenantProvisioner>();

    public TenantProvisioner(IServiceScopeFactory scopes, CmsMigrationsContextCatalog contexts,
        ITenantMirror? mirror = null, ITenantDataProtection? dataProtection = null, ISiteRegistry? sites = null)
    {
        _scopes = scopes ?? throw new ArgumentNullException(nameof(scopes));
        _contexts = contexts;
        _mirror = mirror;
        _dataProtection = dataProtection;
        _sites = sites;
    }

    public async Task<bool> ProvisionAsync(Guid tenantId, CancellationToken ct = default)
    {
        using var _ = TenantOverrideScope.Use(tenantId);
        try
        {
            using var scope = _scopes.CreateScope();
            var services = scope.ServiceProvider;
            foreach (var contextType in _contexts.Contexts.Prepend(typeof(KernelMigrationsDbContext)))
            {
                if (typeof(ICatalogDbContext).IsAssignableFrom(contextType))
                    continue;
                if (services.GetService(contextType) is not DbContext context)
                    continue;
                await context.Database.MigrateAsync(ct);
            }

            var catalog = services.GetRequiredService<CatalogDbContext>();
            var connection = await catalog.Tenants.Where(t => t.Id == tenantId).Select(t => t.ConnectionString).FirstOrDefaultAsync(ct);
            if (_dataProtection != null && connection is { Length: > 0 })
                await _dataProtection.EnsureKeyRingAsync(tenantId, WebWayCMS.Data.Services.Tenancy.TenantConnectionSecret.Unprotect(
                    services.GetService<Microsoft.AspNetCore.DataProtection.IDataProtectionProvider>(), connection), ct);
            if (_mirror != null)
                await _mirror.MirrorAsync(tenantId, ct);
            await SetStateAsync(tenantId, TenantState.Active, onlyFrom: TenantState.Unavailable, ct);
            _logger.Information("Provisioned tenant {TenantId}.", tenantId);
            return true;
        }
        catch (Exception ex)
        {
            _logger.Error(ex, "Provisioning tenant {TenantId} failed; marking it unavailable.", tenantId);
            await MarkUnavailableAsync(tenantId, ct);
            return false;
        }
    }

    public async Task MarkUnavailableAsync(Guid tenantId, CancellationToken ct = default)
    {
        try
        {
            await SetStateAsync(tenantId, TenantState.Unavailable, onlyFrom: TenantState.Active, ct);
        }
        catch (Exception ex)
        {
            _logger.Error(ex, "Could not mark tenant {TenantId} unavailable.", tenantId);
        }
    }

    /// <summary>Changes the state unless it is another one than expected: a disabled tenant stays disabled.</summary>
    private async Task SetStateAsync(Guid tenantId, TenantState state, TenantState onlyFrom, CancellationToken ct)
    {
        using var scope = _scopes.CreateScope();
        var catalog = scope.ServiceProvider.GetRequiredService<CatalogDbContext>();
        var tenant = await catalog.Tenants.FirstOrDefaultAsync(t => t.Id == tenantId && t.State == onlyFrom, ct);
        if (tenant == null)
            return;
        tenant.State = state;
        await catalog.SaveChangesAsync(ct);
        _sites?.Invalidate();
    }

    public async Task ProvisionActiveAsync(CancellationToken ct = default)
    {
        List<Guid> tenantIds;
        using (var scope = _scopes.CreateScope())
        {
            var catalog = scope.ServiceProvider.GetService<CatalogDbContext>();
            if (catalog == null)
                return;
            tenantIds = await catalog.Tenants.AsNoTracking()
                .Where(t => !t.IsDefault && t.State != TenantState.Disabled && t.ConnectionString != null)
                .Select(t => t.Id).ToListAsync(ct);
        }
        foreach (var id in tenantIds)
            await ProvisionAsync(id, ct);
    }
}
