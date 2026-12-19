using System.Collections.Concurrent;

using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Configuration;
using WebWayCMS.Data.DbContexts;

namespace WebWayCMS.Data.Services.Tenancy;

/// <inheritdoc cref="ITenantConnectionResolver"/>
public sealed class TenantConnectionResolver : ITenantConnectionResolver
{
    private readonly IServiceScopeFactory _scopes;
    private readonly IDataProtectionProvider? _dataProtection;
    private readonly ConcurrentDictionary<Guid, string> _cache = new();

    public TenantConnectionResolver(IServiceScopeFactory scopes, IServiceProvider services)
    {
        _scopes = scopes ?? throw new ArgumentNullException(nameof(scopes));
        ArgumentNullException.ThrowIfNull(services);
        MainConnectionString = services.GetService<IConfiguration>()?.GetConnectionString("DefaultConnection")
            ?? string.Empty;
        _dataProtection = services.GetService<IDataProtectionProvider>();
    }

    public string MainConnectionString { get; }

    public async Task<string> ResolveAsync(Guid? tenantId, CancellationToken ct = default)
    {
        if (tenantId is not { } id || id == TenantDefaults.DefaultTenantId)
            return MainConnectionString;
        if (_cache.TryGetValue(id, out var cached))
            return cached;

        using var scope = _scopes.CreateScope();
        var catalog = scope.ServiceProvider.GetRequiredService<CatalogDbContext>();
        var tenant = await catalog.Tenants.AsNoTracking().FirstOrDefaultAsync(t => t.Id == id, ct);
        if (tenant == null || tenant.IsDefault || string.IsNullOrWhiteSpace(tenant.ConnectionString))
            return MainConnectionString;

        var connection = TenantConnectionSecret.Unprotect(_dataProtection, tenant.ConnectionString);
        _cache[id] = connection;
        return connection;
    }

    /// <summary>Forgets a tenant's cached connection (after an update).</summary>
    public void Invalidate(Guid tenantId) => _cache.TryRemove(tenantId, out _);
}
