using System.Diagnostics.CodeAnalysis;

using System.Collections.Concurrent;

using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

using WebWayCMS.Data.DbContexts;

namespace WebWayCMS.Data.Services.Tenancy;

/// <inheritdoc cref="ITenantDataProtection"/>
[ExcludeFromCodeCoverage]
public sealed class TenantDataProtection : ITenantDataProtection
{
    private readonly ConcurrentDictionary<Guid, IDataProtectionProvider> _providers = new();

    public Task<IDataProtectionProvider> GetAsync(Guid tenantId, string connectionString, CancellationToken ct = default)
    {
        if (_providers.TryGetValue(tenantId, out var existing))
            return Task.FromResult(existing);
        var services = new ServiceCollection();
        services.AddDataProtection()
            .SetApplicationName($"WebWayCMS:{tenantId}")
            .PersistKeysToDbContext<CatalogDbContext>();
        services.AddDbContext<CatalogDbContext>(o => o.UseNpgsql(connectionString, b => b.MigrationsHistoryTable(CatalogDbContext.HistoryTable)));
        var provider = services.BuildServiceProvider();
        _providers[tenantId] = provider.GetRequiredService<IDataProtectionProvider>();
        return Task.FromResult(_providers[tenantId]);
    }

    public async Task EnsureKeyRingAsync(Guid tenantId, string connectionString, CancellationToken ct = default)
    {
        var provider = await GetAsync(tenantId, connectionString, ct);
        provider.CreateProtector("WebWayCMS.KeyRingWarmup").Protect("warmup");
        await Task.CompletedTask;
    }
}
