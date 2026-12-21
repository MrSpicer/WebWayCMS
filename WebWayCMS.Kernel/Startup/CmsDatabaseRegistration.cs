using System.Diagnostics.CodeAnalysis;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Services.Caching;
using WebWayCMS.Data.Services.Lifecycle;
using WebWayCMS.Data.Services.Permissions;
using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Data.Services.Tenancy;

namespace WebWayCMS.Startup;

[ExcludeFromCodeCoverage]
internal static class CmsDatabaseRegistration
{
    internal static void ConfigureDatabaseServices(IServiceCollection services, IConfiguration configuration)
    {
        // Two CmsDbContext instances with different extension sets in one process would otherwise
        // share a stale model — fold the extension types into the model cache key.
        // CmsDbContext has no migrations: the kernel's and the modules' migrations-only contexts create its tables.
        // The interceptor flags public changes on every save and bumps the cross-host generation
        // stamp at commit (CmsCachingRegistration registers it). The lifecycle interceptor
        // makes the content writes recorded inside a transaction count (or drops them) when it ends.
        services.AddSingleton<ContentLifecycleTransactionInterceptor>();
        services.AddSingleton<ITenantConnectionResolver, TenantConnectionResolver>();
        var tenancy = Tenancy(configuration);
        if (tenancy.IsIsolated)
            services.AddScoped<IScopedTenantConnectionResolver, IsolatedScopedTenantConnectionResolver>();
        else
            services.AddScoped<IScopedTenantConnectionResolver, ScopedTenantConnectionResolver>();
        services.AddSingleton<ITenantContext, TenantContext>();
        services.AddSingleton<ITenantDataProtection, TenantDataProtection>();
        services.AddSingleton<ITenantMirror, TenantMirror>();
        services.AddSingleton<ITenantDatabase, PostgresTenantDatabase>();
        services.AddSingleton<ITenantProvisioner, TenantProvisioner>();
        services.AddSingleton<ISitePreparer, SitePreparer>();
        services.AddSingleton<ITenantSecretPolicy, TenantSecretPolicy>();
        if (tenancy.PreparesDatabases)
            services.AddHostedService<TenantReconcileService>();
        services.AddScoped<ITenantService, TenantService>();
        services.AddScoped<ICatalogGuard, AllowAllCatalogGuard>();
        services.AddScoped<IPermissionRuleService, PermissionRuleService>();
        // The declared default rules, stored once each by the admin host's boot (the ledger keeps a deleted default away).
        services.AddScoped<PermissionDefaultsSeeder>();
        if (tenancy.IsIsolated)
        {
            services.AddDbContext<CatalogDbContext>((sp, options) => ConfigureTenant(sp, options, CatalogDbContext.HistoryTable));
        }
        else
        {
            var connectionString = ConnectionString(configuration);
            services.AddDbContext<CatalogDbContext>((sp, options) =>
                Configure(options, connectionString, CatalogDbContext.HistoryTable)
                    .AddInterceptors(sp.GetRequiredService<CatalogChangeInterceptor>()));
        }
        services.AddDbContext<CmsDbContext>((sp, options) =>
            ConfigureTenant(sp, options, KernelMigrationsDbContext.HistoryTable)
                .AddInterceptors(
                    sp.GetRequiredService<PublicContentChangeInterceptor>(),
                    sp.GetRequiredService<ContentLifecycleTransactionInterceptor>()));
        AddContext<KernelMigrationsDbContext>(services, configuration, KernelMigrationsDbContext.HistoryTable);

        services.AddScoped<IProvisioningLock, PostgresProvisioningLock>();

#if DEBUG
        services.AddDatabaseDeveloperPageExceptionFilter();
#endif
    }

    /// <summary>Registers a context of the kernel, a module or the host on the CMS's database.</summary>
    internal static void AddContext<TContext>(IServiceCollection services, IConfiguration configuration, string historyTable)
        where TContext : DbContext
    {
        var connectionString = ConnectionString(configuration);
        if (typeof(ICatalogDbContext).IsAssignableFrom(typeof(TContext)))
        {
            services.AddDbContext<TContext>(options => Configure(options, connectionString, historyTable));
            return;
        }
        services.AddDbContext<TContext>((sp, options) => ConfigureTenant(sp, options, historyTable));
    }

    /// <summary>Puts a context on the database of the current tenant, with a bounded pool when it is a tenant's own.</summary>
    private static DbContextOptionsBuilder ConfigureTenant(IServiceProvider services, DbContextOptionsBuilder options, string historyTable)
    {
        var tenancy = services.GetRequiredService<IOptions<TenancyOptions>>().Value;
        var connection = services.GetRequiredService<IScopedTenantConnectionResolver>()
            .Resolve(services.GetRequiredService<ITenantContext>().TenantId);
        var isMain = !tenancy.IsIsolated && connection == services.GetRequiredService<ITenantConnectionResolver>().MainConnectionString;
        return Configure(options, isMain ? connection : TenantConnectionPool.Limit(connection, tenancy.MaxPoolSize), historyTable);
    }

    private static DbContextOptionsBuilder Configure(DbContextOptionsBuilder options, string connectionString, string historyTable)
        => options.UseNpgsql(connectionString, b => b.MigrationsHistoryTable(historyTable))
            .ReplaceService<IModelCacheKeyFactory, CmsModelCacheKeyFactory>()
            .ConfigureWarnings(w => w.Ignore(
                // The Site filter is on nodes, versions and content rows, not on the rows that hang off a
                // version or node by id (relations, page-history snapshots, seed records); those are always
                // reached through an id that is already in the current site.
                CoreEventId.PossibleIncorrectRequiredNavigationWithQueryFilterInteractionWarning,
                // Modules extend the models and migrate their part themselves, so at runtime a model legitimately
                // differs from its own migrations.
                RelationalEventId.PendingModelChangesWarning));

    private static TenancyOptions Tenancy(IConfiguration configuration)
        => configuration.GetSection(TenancyOptions.SectionName).Get<TenancyOptions>() ?? new TenancyOptions();

    /// <summary>The main database. An isolated host is given none: its first tenant's stands in for it.</summary>
    private static string ConnectionString(IConfiguration configuration)
        => (Tenancy(configuration) is { IsIsolated: true } isolated
                ? isolated.Tenants[0].ConnectionString
                : configuration.GetConnectionString("DefaultConnection"))
            ?? throw new InvalidOperationException("Connection string 'DefaultConnection' not found.");
}
