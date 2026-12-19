using System.Diagnostics.CodeAnalysis;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

using Serilog;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;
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
    private readonly ILogger _logger = Log.ForContext<TenantProvisioner>();

    public TenantProvisioner(IServiceScopeFactory scopes, CmsMigrationsContextCatalog contexts,
        ITenantMirror? mirror = null, ITenantDataProtection? dataProtection = null)
    {
        _scopes = scopes ?? throw new ArgumentNullException(nameof(scopes));
        _contexts = contexts;
        _mirror = mirror;
        _dataProtection = dataProtection;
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

            await MirrorSitesAsync(services, tenantId, ct);
            var catalog = services.GetRequiredService<CatalogDbContext>();
            var connection = await catalog.Tenants.Where(t => t.Id == tenantId).Select(t => t.ConnectionString).FirstOrDefaultAsync(ct);
            if (_dataProtection != null && connection is { Length: > 0 })
                await _dataProtection.EnsureKeyRingAsync(tenantId, WebWayCMS.Data.Services.Tenancy.TenantConnectionSecret.Unprotect(
                    services.GetService<Microsoft.AspNetCore.DataProtection.IDataProtectionProvider>(), connection), ct);
            if (_mirror != null)
                await _mirror.MirrorAsync(tenantId, ct);
            _logger.Information("Provisioned tenant {TenantId}.", tenantId);
            return true;
        }
        catch (Exception ex)
        {
            _logger.Error(ex, "Provisioning tenant {TenantId} failed; marking it unavailable.", tenantId);
            try
            {
                using var scope = _scopes.CreateScope();
                var catalog = scope.ServiceProvider.GetRequiredService<CatalogDbContext>();
                var tenant = await catalog.Tenants.FirstOrDefaultAsync(t => t.Id == tenantId, ct);
                if (tenant != null)
                {
                    tenant.State = TenantState.Unavailable;
                    await catalog.SaveChangesAsync(ct);
                }
            }
            catch (Exception markEx)
            {
                _logger.Error(markEx, "Could not mark tenant {TenantId} unavailable.", tenantId);
            }
            return false;
        }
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
                .Where(t => !t.IsDefault && t.State == TenantState.Active && t.ConnectionString != null)
                .Select(t => t.Id).ToListAsync(ct);
        }
        foreach (var id in tenantIds)
            await ProvisionAsync(id, ct);
    }

    private static async Task MirrorSitesAsync(IServiceProvider services, Guid tenantId, CancellationToken ct)
    {
        var catalog = services.GetRequiredService<CatalogDbContext>();
        var sites = await catalog.Sites.AsNoTracking()
            .Include(s => s.Hostnames).Include(s => s.Cultures)
            .Where(s => s.TenantId == tenantId)
            .ToListAsync(ct);
        var tenantContext = services.GetRequiredService<CmsDbContext>();
        foreach (var site in sites)
        {
            var existing = await tenantContext.Set<SiteDTO>()
                .Include(s => s.Hostnames).Include(s => s.Cultures)
                .FirstOrDefaultAsync(s => s.Id == site.Id, ct);
            if (existing == null)
            {
                existing = new SiteDTO { Id = site.Id, TenantId = site.TenantId };
                tenantContext.Set<SiteDTO>().Add(existing);
            }
            existing.Name = site.Name;
            existing.IsDefault = site.IsDefault;
            existing.CreatedUtc = site.CreatedUtc;
            existing.DefaultPageLayoutNodeId = site.DefaultPageLayoutNodeId;
            existing.Hostnames.Clear();
            existing.Cultures.Clear();
            foreach (var h in site.Hostnames)
                existing.Hostnames.Add(new SiteHostnameDTO { Id = h.Id, SiteId = site.Id, Hostname = h.Hostname, IsPrimary = h.IsPrimary, Kind = h.Kind });
            foreach (var c in site.Cultures)
                existing.Cultures.Add(new SiteCultureDTO { Id = c.Id, SiteId = site.Id, Culture = c.Culture, IsDefault = c.IsDefault, IsPublic = c.IsPublic, Order = c.Order });
        }
        await tenantContext.SaveChangesAsync(ct);
    }
}
