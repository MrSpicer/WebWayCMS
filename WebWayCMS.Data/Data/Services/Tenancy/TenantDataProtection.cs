using System.Collections.Concurrent;

using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

using WebWayCMS.Data.DbContexts;

namespace WebWayCMS.Data.Services.Tenancy;

/// <inheritdoc cref="ITenantDataProtection"/>
public sealed class TenantDataProtection : ITenantDataProtection, IDisposable
{
    private readonly ConcurrentDictionary<Guid, Ring> _rings = new();
    private readonly Action<DbContextOptionsBuilder, string> _connect;

    private sealed record Ring(string Connection, ServiceProvider Services);

    public TenantDataProtection(IOptions<TenancyOptions> options)
        : this(Npgsql(options))
    {
    }

    internal TenantDataProtection(Action<DbContextOptionsBuilder, string> connect)
        => _connect = connect;

    private static Action<DbContextOptionsBuilder, string> Npgsql(IOptions<TenancyOptions> options)
    {
        var limit = (options ?? throw new ArgumentNullException(nameof(options))).Value.MaxPoolSize;
        return (o, connection) => o.UseNpgsql(
            TenantConnectionPool.Limit(connection, limit), b => b.MigrationsHistoryTable(CatalogDbContext.HistoryTable));
    }

    /// <summary>The application name a tenant's own key ring is used under, here and on its isolated hosts.</summary>
    public static string ApplicationName(Guid tenantId) => $"WebWayCMS:{tenantId}";

    public Task<IDataProtectionProvider> GetAsync(Guid tenantId, string connectionString, CancellationToken ct = default)
    {
        // Another database holds another key ring. The replaced one is not disposed: a caller may still be using it.
        var ring = _rings.AddOrUpdate(tenantId, _ => Open(tenantId, connectionString),
            (_, known) => known.Connection == connectionString ? known : Open(tenantId, connectionString));
        return Task.FromResult(ring.Services.GetRequiredService<IDataProtectionProvider>());
    }

    public async Task EnsureKeyRingAsync(Guid tenantId, string connectionString, CancellationToken ct = default)
        => (await GetAsync(tenantId, connectionString, ct)).CreateProtector("WebWayCMS.KeyRingWarmup").Protect("warmup");

    private Ring Open(Guid tenantId, string connectionString)
    {
        var services = new ServiceCollection();
        services.AddDataProtection()
            .SetApplicationName(ApplicationName(tenantId))
            .PersistKeysToDbContext<CatalogDbContext>();
        services.AddDbContext<CatalogDbContext>(o => _connect(o, connectionString));
        return new Ring(connectionString, services.BuildServiceProvider());
    }

    public void Dispose()
    {
        foreach (var ring in _rings.Values)
            ring.Services.Dispose();
    }
}
