using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Services.Tenancy;

namespace WebWayCMS.Startup;

/// <inheritdoc cref="ITenantDatabase"/>
[ExcludeFromCodeCoverage]
internal sealed class PostgresTenantDatabase : ITenantDatabase
{
    private readonly IServiceScopeFactory _scopes;
    private readonly bool _isolated;
    private readonly ConcurrentDictionary<Guid, bool> _migrated = new();

    public PostgresTenantDatabase(IServiceScopeFactory scopes, IOptions<TenancyOptions> tenancy)
    {
        _scopes = scopes ?? throw new ArgumentNullException(nameof(scopes));
        _isolated = (tenancy ?? throw new ArgumentNullException(nameof(tenancy))).Value.IsIsolated;
    }

    public async Task MigrateAsync(Guid tenantId, CancellationToken ct = default)
    {
        using var tenant = TenantOverrideScope.Use(tenantId);
        await using var scope = _scopes.CreateAsyncScope();
        // The lock is in the tenant's own database, so it also creates that database when it doesn't exist.
        await using var held = await scope.ServiceProvider.GetRequiredService<IProvisioningLock>().AcquireAsync(ct);
        CmsMigrationRunner.MigrateTenant(scope.ServiceProvider);
    }

    public async Task<string?> ProbeAsync(Guid tenantId, CancellationToken ct = default)
    {
        using var tenant = TenantOverrideScope.Use(tenantId);
        await using var scope = _scopes.CreateAsyncScope();
        var services = scope.ServiceProvider;
        if (!await services.GetRequiredService<CmsDbContext>().Database.CanConnectAsync(ct))
            return "The database can't be reached.";
        // A migrated database stays migrated for as long as this host's code runs.
        if (_migrated.ContainsKey(tenantId))
            return null;

        IEnumerable<Type> contexts = [typeof(KernelMigrationsDbContext), .. services.GetService<CmsMigrationsContextCatalog>()?.Contexts ?? []];
        if (tenantId == TenantDefaults.DefaultTenantId && !_isolated)
            contexts = contexts.Append(typeof(CatalogDbContext));
        else
            contexts = contexts.Where(c => !typeof(ICatalogDbContext).IsAssignableFrom(c));
        foreach (var context in contexts.Select(services.GetService).OfType<DbContext>())
        {
            if (!await IsMigratedAsync(context, ct))
                return $"The database is not migrated yet ({context.GetType().Name}).";
        }
        _migrated[tenantId] = true;
        return null;
    }

    private static async Task<bool> IsMigratedAsync(DbContext context, CancellationToken ct)
    {
        // Reading a history table that doesn't exist is an error EF logs, on every probe until the database is migrated.
        var history = context.GetService<IDbContextOptions>().Extensions.OfType<RelationalOptionsExtension>().First().MigrationsHistoryTableName;
        if (context.Database.IsNpgsql()
            && !await context.Database.SqlQuery<bool>($"SELECT to_regclass(quote_ident({history})) IS NOT NULL AS \"Value\"").SingleAsync(ct))
            return false;
        return !(await context.Database.GetPendingMigrationsAsync(ct)).Any();
    }
}
