using System.Security.Cryptography;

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
        var changed = await MirrorSitesAsync(tenant, tenantId, sites, ct);
        await MirrorSettingsAsync(catalog, tenant, tenantId, connection, sites.Select(s => s.Id).ToList(), ct);
        await MirrorPermissionRulesAsync(catalog, tenant, tenantId, sites.Select(s => s.Id).ToList(), ct);
        // Nothing differs in a periodic run as a rule, and then the tenant's caches stay as they are.
        if (!changed && !tenant.ChangeTracker.HasChanges())
            return;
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
                "The sites and settings of tenant {TenantId} could not be copied to its database; the next periodic run copies them.", tenantId);
        }
    }

    public async Task TryMarkDisabledAsync(Guid tenantId, CancellationToken ct = default)
    {
        try
        {
            using var tenantScope = TenantOverrideScope.Use(tenantId);
            using var scope = _scopes.CreateScope();
            var catalog = scope.ServiceProvider.GetRequiredService<CatalogDbContext>();
            if (!await IsDisabledAsync(catalog, tenantId, ct))
                return;

            // Only the mark: nothing migrates a disabled tenant's database, so the rest of it may be behind.
            var tenant = scope.ServiceProvider.GetRequiredService<CmsDbContext>();
            if (await tenant.Set<SiteSettingDTO>().AnyAsync(s => s.Key == Settings.SiteSettingKeys.TenantDisabled && s.ScopeId == tenantId, ct))
                return;
            tenant.Set<SiteSettingDTO>().Add(DisabledMark(tenantId));
            await tenant.SaveChangesAsync(ct);
            await _cacheGeneration.BumpAsync(ct);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            Serilog.Log.ForContext<TenantMirror>().Warning(ex,
                "Disabled tenant {TenantId} could not be marked in its database, so an isolated host keeps serving it; the next periodic run tries again.", tenantId);
        }
    }

    private static Task<bool> IsDisabledAsync(CatalogDbContext catalog, Guid tenantId, CancellationToken ct)
        => catalog.Tenants.AnyAsync(t => t.Id == tenantId && t.State == TenantState.Disabled, ct);

    private static SiteSettingDTO DisabledMark(Guid tenantId) => new()
    {
        Id = Guid.NewGuid(), Scope = SiteSettingScope.Tenant, ScopeId = tenantId, Key = Settings.SiteSettingKeys.TenantDisabled, Value = "true"
    };

    /// <summary>Copies the sites; true when it saved a part already, which the caller's change tracker no longer shows.</summary>
    private static async Task<bool> MirrorSitesAsync(CmsDbContext tenant, Guid tenantId, IReadOnlyList<SiteDTO> sites, CancellationToken ct)
    {
        var mirrored = await tenant.Set<SiteDTO>().Include(s => s.Hostnames).Include(s => s.Cultures)
            .Where(s => s.TenantId == tenantId).ToListAsync(ct);

        // A site the catalog no longer has: its content was removed with it (SiteService.DeleteAsync).
        foreach (var gone in mirrored.Where(m => sites.All(s => s.Id != m.Id)))
        {
            tenant.Set<SiteHostnameDTO>().RemoveRange(gone.Hostnames);
            tenant.Set<SiteCultureDTO>().RemoveRange(gone.Cultures);
            tenant.Set<SiteDTO>().Remove(gone);
        }

        // The filtered index allows one default site, and EF can't see that one row's update frees it for another's.
        foreach (var former in mirrored.Where(m => m.IsDefault && sites.Any(s => s.Id == m.Id && !s.IsDefault)))
            former.IsDefault = false;
        var changed = tenant.ChangeTracker.HasChanges();
        await tenant.SaveChangesAsync(ct);

        foreach (var site in sites)
        {
            var existing = mirrored.FirstOrDefault(m => m.Id == site.Id);
            if (existing == null)
            {
                existing = new SiteDTO { Id = site.Id };
                tenant.Set<SiteDTO>().Add(existing);
            }
            // The default page layout is left alone: it is a node of this database, so it is kept here only.
            existing.TenantId = site.TenantId;
            existing.Name = site.Name;
            existing.PublicTheme = site.PublicTheme;
            existing.AdminTheme = site.AdminTheme;
            existing.IsDefault = site.IsDefault;
            existing.CreatedUtc = site.CreatedUtc;

            // Replaced when they differ. Added explicitly: a row with its key already set, reached only through the
            // navigation, would be taken for an existing one.
            var hostnames = site.Hostnames.Select(h => h with { Id = Guid.Empty }).ToHashSet();
            if (!hostnames.SetEquals(existing.Hostnames.Select(h => h with { Id = Guid.Empty })))
            {
                tenant.Set<SiteHostnameDTO>().RemoveRange(existing.Hostnames);
                tenant.Set<SiteHostnameDTO>().AddRange(hostnames.Select(h => h with { Id = Guid.NewGuid() }));
            }
            var cultures = site.Cultures.Select(c => c with { Id = Guid.Empty }).ToHashSet();
            if (!cultures.SetEquals(existing.Cultures.Select(c => c with { Id = Guid.Empty })))
            {
                tenant.Set<SiteCultureDTO>().RemoveRange(existing.Cultures);
                tenant.Set<SiteCultureDTO>().AddRange(cultures.Select(c => c with { Id = Guid.NewGuid() }));
            }
        }
        return changed;
    }

    /// <summary>Copies the tenant's and its sites' settings, secrets protected with the tenant's own keys.</summary>
    private async Task MirrorSettingsAsync(
        CatalogDbContext catalog, CmsDbContext tenant, Guid tenantId, string connection, List<Guid> siteIds, CancellationToken ct)
    {
        var tenantProvider = await _tenantProtection.GetAsync(tenantId, connection, ct);
        var catalogProtector = _catalogProtection.CreateProtector(Settings.SiteSettings.ProtectorPurpose);
        var tenantProtector = tenantProvider.CreateProtector(Settings.SiteSettings.ProtectorPurpose);

        var rows = await catalog.SiteSettings.AsNoTracking()
            .Where(s => (s.Scope == SiteSettingScope.Tenant && s.ScopeId == tenantId)
                || (s.Scope == SiteSettingScope.Site && siteIds.Contains(s.ScopeId)))
            .ToListAsync(ct);
        if (await IsDisabledAsync(catalog, tenantId, ct))
            rows.Add(DisabledMark(tenantId));
        // Without a row in the catalog a mirrored one goes, so those of a deleted site do too.
        var mirrored = await tenant.Set<SiteSettingDTO>().ToListAsync(ct);

        foreach (var row in rows)
        {
            var value = row.IsSecret ? catalogProtector.Unprotect(row.Value) : row.Value;
            var existing = mirrored.FirstOrDefault(m => (m.Scope, m.ScopeId, m.Key) == (row.Scope, row.ScopeId, row.Key));
            if (existing != null)
            {
                mirrored.Remove(existing);
                // Protecting gives another text each time, so only a secret that differs is protected again.
                if (existing.IsSecret == row.IsSecret && Read(existing, tenantProtector) == value)
                    continue;
                existing.IsSecret = row.IsSecret;
                existing.Value = Stored(value, row.IsSecret);
                continue;
            }
            tenant.Set<SiteSettingDTO>().Add(row with { Id = Guid.NewGuid(), Value = Stored(value, row.IsSecret) });
        }
        tenant.Set<SiteSettingDTO>().RemoveRange(mirrored);

        string Stored(string value, bool secret) => secret ? tenantProtector.Protect(value) : value;
    }

    /// <summary>
    /// Copies the role rules that apply to the tenant: system rules, its own and its sites'. Item rules belong to this
    /// database and are left alone.
    /// </summary>
    private static async Task MirrorPermissionRulesAsync(
        CatalogDbContext catalog, CmsDbContext tenant, Guid tenantId, List<Guid> siteIds, CancellationToken ct)
    {
        var rows = await catalog.PermissionRules.AsNoTracking()
            .Where(r => r.NodeId == null
                && (r.Scope == PermissionRuleScope.System
                    || (r.Scope == PermissionRuleScope.Tenant && r.ScopeId == tenantId)
                    || (r.Scope == PermissionRuleScope.Site && r.ScopeId != null && siteIds.Contains(r.ScopeId.Value))))
            .ToListAsync(ct);
        var mirrored = await tenant.Set<PermissionRuleDTO>().Where(r => r.NodeId == null).ToListAsync(ct);
        foreach (var row in rows)
        {
            var existing = mirrored.FirstOrDefault(m => m.Id == row.Id);
            if (existing == null)
            {
                tenant.Set<PermissionRuleDTO>().Add(row);
                continue;
            }
            mirrored.Remove(existing);
            if (existing != row)
                tenant.Entry(existing).CurrentValues.SetValues(row);
        }
        tenant.Set<PermissionRuleDTO>().RemoveRange(mirrored);
    }

    /// <summary>A mirrored value as it was before protection; null when the tenant's keys can't read it.</summary>
    private static string? Read(SiteSettingDTO row, IDataProtector protector)
    {
        if (!row.IsSecret)
            return row.Value;
        try
        {
            return protector.Unprotect(row.Value);
        }
        catch (CryptographicException)
        {
            return null;
        }
    }
}
