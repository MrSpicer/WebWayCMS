using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Caching;

namespace WebWayCMS.Data.Services.Tenancy;

/// <inheritdoc cref="ITenantMirror"/>
public sealed class TenantMirror : ITenantMirror
{
    private readonly IServiceScopeFactory _scopes;
    private readonly ITenantConnectionResolver _connections;
    private readonly IDataProtectionProvider _catalogProtection;
    private readonly ITenantDataProtection _tenantProtection;
    private readonly ICacheGenerationStore _cacheGeneration;

    public TenantMirror(
        IServiceScopeFactory scopes,
        ITenantConnectionResolver connections,
        IDataProtectionProvider catalogProtection,
        ITenantDataProtection tenantProtection,
        ICacheGenerationStore cacheGeneration)
    {
        _scopes = scopes ?? throw new ArgumentNullException(nameof(scopes));
        _connections = connections ?? throw new ArgumentNullException(nameof(connections));
        _catalogProtection = catalogProtection ?? throw new ArgumentNullException(nameof(catalogProtection));
        _tenantProtection = tenantProtection ?? throw new ArgumentNullException(nameof(tenantProtection));
        _cacheGeneration = cacheGeneration ?? throw new ArgumentNullException(nameof(cacheGeneration));
    }

    public async Task MirrorAsync(Guid tenantId, CancellationToken ct = default)
    {
        if (tenantId == Guid.Empty || tenantId == TenantDefaults.DefaultTenantId)
            return;
        var connection = await _connections.ResolveAsync(tenantId, ct);
        if (string.IsNullOrWhiteSpace(connection) || connection == _connections.MainConnectionString)
            return;

        // The content context of a scope opened for the tenant is the tenant's database.
        using var tenantScope = TenantOverrideScope.Use(tenantId);
        using var scope = _scopes.CreateScope();
        var catalog = scope.ServiceProvider.GetRequiredService<CatalogDbContext>();
        var tenant = scope.ServiceProvider.GetRequiredService<CmsDbContext>();

        var sites = await catalog.Sites.AsNoTracking().Include(s => s.Hostnames).Include(s => s.Cultures)
            .Where(s => s.TenantId == tenantId).ToListAsync(ct);
        await MirrorSitesAsync(tenant, sites, ct);
        await MirrorSettingsAsync(catalog, tenant, tenantId, connection, sites.Select(s => s.Id).ToList(), ct);
        await tenant.SaveChangesAsync(ct);

        await _cacheGeneration.BumpAsync(ct);
    }

    public async Task TryMirrorAsync(Guid tenantId, CancellationToken ct = default)
    {
        if (tenantId == Guid.Empty || tenantId == TenantDefaults.DefaultTenantId)
            return;
        try
        {
            using (var scope = _scopes.CreateScope())
            {
                var catalog = scope.ServiceProvider.GetRequiredService<CatalogDbContext>();
                if (!await catalog.Tenants.AnyAsync(t => t.Id == tenantId && t.State == TenantState.Active, ct))
                    return;
            }
            await MirrorAsync(tenantId, ct);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            Serilog.Log.ForContext<TenantMirror>().Error(ex,
                "The sites and settings of tenant {TenantId} could not be copied to its database; its next provisioning copies them.", tenantId);
        }
    }

    private static async Task MirrorSitesAsync(CmsDbContext tenant, IReadOnlyList<SiteDTO> sites, CancellationToken ct)
    {
        foreach (var site in sites)
        {
            var existing = await tenant.Set<SiteDTO>().Include(s => s.Hostnames).Include(s => s.Cultures)
                .FirstOrDefaultAsync(s => s.Id == site.Id, ct);
            if (existing == null)
            {
                existing = new SiteDTO { Id = site.Id };
                tenant.Set<SiteDTO>().Add(existing);
            }
            existing.TenantId = site.TenantId;
            existing.Name = site.Name;
            existing.IsDefault = site.IsDefault;
            existing.CreatedUtc = site.CreatedUtc;
            existing.DefaultPageLayoutNodeId = site.DefaultPageLayoutNodeId;

            // Added explicitly: a row with its key already set, reached only through the navigation, would be taken
            // for an existing one.
            tenant.Set<SiteHostnameDTO>().RemoveRange(existing.Hostnames);
            tenant.Set<SiteCultureDTO>().RemoveRange(existing.Cultures);
            tenant.Set<SiteHostnameDTO>().AddRange(site.Hostnames.Select(h => h with { Id = Guid.NewGuid() }));
            tenant.Set<SiteCultureDTO>().AddRange(site.Cultures.Select(c => c with { Id = Guid.NewGuid() }));
        }
    }

    /// <summary>Copies the tenant's and its sites' settings, secrets protected with the tenant's own keys.</summary>
    private async Task MirrorSettingsAsync(
        CatalogDbContext catalog, CmsDbContext tenant, Guid tenantId, string connection, List<Guid> siteIds, CancellationToken ct)
    {
        IQueryable<SiteSettingDTO> Own(IQueryable<SiteSettingDTO> rows)
            => rows.Where(s => (s.Scope == SiteSettingScope.Tenant && s.ScopeId == tenantId)
                || (s.Scope == SiteSettingScope.Site && siteIds.Contains(s.ScopeId)));

        var tenantProvider = await _tenantProtection.GetAsync(tenantId, connection, ct);
        var catalogProtector = _catalogProtection.CreateProtector(Settings.SiteSettings.ProtectorPurpose);
        var tenantProtector = tenantProvider.CreateProtector(Settings.SiteSettings.ProtectorPurpose);

        var rows = await Own(catalog.SiteSettings.AsNoTracking()).ToListAsync(ct);
        tenant.Set<SiteSettingDTO>().RemoveRange(await Own(tenant.Set<SiteSettingDTO>()).ToListAsync(ct));
        tenant.Set<SiteSettingDTO>().AddRange(rows.Select(row => row with
        {
            Id = Guid.NewGuid(),
            Value = row.IsSecret ? tenantProtector.Protect(catalogProtector.Unprotect(row.Value)) : row.Value
        }));
    }
}
