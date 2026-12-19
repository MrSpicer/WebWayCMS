using System.Diagnostics.CodeAnalysis;

using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;

namespace WebWayCMS.Data.Services.Tenancy;

/// <inheritdoc cref="ITenantMirror"/>
[ExcludeFromCodeCoverage]
public sealed class TenantMirror : ITenantMirror
{
    private readonly IServiceScopeFactory _scopes;
    private readonly ITenantConnectionResolver _connections;
    private readonly IDataProtectionProvider _catalogProtection;
    private readonly ITenantDataProtection _tenantProtection;
    private readonly IConfiguration? _configuration;

    public TenantMirror(
        IServiceScopeFactory scopes,
        ITenantConnectionResolver connections,
        IDataProtectionProvider catalogProtection,
        ITenantDataProtection tenantProtection,
        IConfiguration? configuration = null)
    {
        _scopes = scopes ?? throw new ArgumentNullException(nameof(scopes));
        _connections = connections ?? throw new ArgumentNullException(nameof(connections));
        _catalogProtection = catalogProtection ?? throw new ArgumentNullException(nameof(catalogProtection));
        _tenantProtection = tenantProtection ?? throw new ArgumentNullException(nameof(tenantProtection));
        _configuration = configuration;
    }

    public async Task MirrorAsync(Guid tenantId, CancellationToken ct = default)
    {
        if (tenantId == Guid.Empty || tenantId == TenantDefaults.DefaultTenantId)
            return;
        var connection = await _connections.ResolveAsync(tenantId, ct);
        if (string.IsNullOrWhiteSpace(connection) || connection == _connections.MainConnectionString)
            return;
        List<SiteDTO> sites;
        List<SiteSettingDTO> settings;
        using (var scope = _scopes.CreateScope())
        {
            var catalog = scope.ServiceProvider.GetRequiredService<CatalogDbContext>();
            sites = await catalog.Sites.AsNoTracking().Include(s => s.Hostnames).Include(s => s.Cultures)
                .Where(s => s.TenantId == tenantId).ToListAsync(ct);
            var ids = sites.Select(s => s.Id).ToList();
            settings = await catalog.SiteSettings.AsNoTracking()
                .Where(s => (s.Scope == SiteSettingScope.Tenant && s.ScopeId == tenantId)
                    || (s.Scope == SiteSettingScope.Site && ids.Contains(s.ScopeId)))
                .ToListAsync(ct);
        }

        var tenantProtection = await _tenantProtection.GetAsync(tenantId, connection, ct);
        var catalogProtector = _catalogProtection.CreateProtector(Settings.SiteSettings.ProtectorPurpose);
        var tenantProtector = tenantProtection.CreateProtector(Settings.SiteSettings.ProtectorPurpose);
        var options = new DbContextOptionsBuilder<CatalogDbContext>().UseNpgsql(connection).Options;
        await using var tenant = new CatalogDbContext(options);
        foreach (var site in sites)
        {
            var existing = await tenant.Sites.Include(s => s.Hostnames).Include(s => s.Cultures)
                .FirstOrDefaultAsync(s => s.Id == site.Id, ct);
            if (existing == null)
            {
                existing = new SiteDTO { Id = site.Id };
                tenant.Sites.Add(existing);
            }
            existing.TenantId = site.TenantId;
            existing.Name = site.Name;
            existing.IsDefault = site.IsDefault;
            existing.CreatedUtc = site.CreatedUtc;
            existing.DefaultPageLayoutNodeId = site.DefaultPageLayoutNodeId;
            existing.Hostnames.Clear();
            existing.Cultures.Clear();
            foreach (var h in site.Hostnames)
                existing.Hostnames.Add(new SiteHostnameDTO { Id = Guid.NewGuid(), SiteId = site.Id, Hostname = h.Hostname, IsPrimary = h.IsPrimary, Kind = h.Kind });
            foreach (var c in site.Cultures)
                existing.Cultures.Add(new SiteCultureDTO { Id = Guid.NewGuid(), SiteId = site.Id, Culture = c.Culture, IsDefault = c.IsDefault, IsPublic = c.IsPublic, Order = c.Order });
        }
        await tenant.SaveChangesAsync(ct);

        var idsAll = sites.Select(s => s.Id).ToList();
        var existingSettings = await tenant.SiteSettings
            .Where(s => (s.Scope == SiteSettingScope.Tenant && s.ScopeId == tenantId)
                || (s.Scope == SiteSettingScope.Site && idsAll.Contains(s.ScopeId)))
            .ToListAsync(ct);
        tenant.SiteSettings.RemoveRange(existingSettings);
        foreach (var row in settings)
        {
            var value = row.IsSecret ? tenantProtector.Protect(catalogProtector.Unprotect(row.Value)) : row.Value;
            tenant.SiteSettings.Add(new SiteSettingDTO
            {
                Id = Guid.NewGuid(), Scope = row.Scope, ScopeId = row.ScopeId, Key = row.Key, Value = value, IsSecret = row.IsSecret
            });
        }
        var stamp = await tenant.Set<CacheGenerationDTO>().FirstOrDefaultAsync(r => r.Id == 1, ct);
        if (stamp == null)
            tenant.Set<CacheGenerationDTO>().Add(new CacheGenerationDTO { Id = 1, Value = 1 });
        else
            stamp.Value++;
        await tenant.SaveChangesAsync(ct);
    }
}
