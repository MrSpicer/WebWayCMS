using System.Diagnostics.CodeAnalysis;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Services.Caching;
using WebWayCMS.Data.Services.Lifecycle;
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
        var tenancyConfigured = configuration.GetSection(WebWayCMS.TenancyOptions.SectionName).Get<WebWayCMS.TenancyOptions>();
        var isolatedConfigured = string.Equals(tenancyConfigured?.Mode, "Isolated", StringComparison.OrdinalIgnoreCase);
        if (isolatedConfigured)
            services.AddScoped<IScopedTenantConnectionResolver, IsolatedScopedTenantConnectionResolver>();
        else
            services.AddScoped<IScopedTenantConnectionResolver, ScopedTenantConnectionResolver>();
        services.AddSingleton<ITenantContext, TenantContext>();
        services.AddSingleton<ITenantDataProtection, TenantDataProtection>();
        services.AddSingleton<ITenantMirror, TenantMirror>();
        services.AddSingleton<ITenantProvisioner, TenantProvisioner>();
        services.AddScoped<ITenantService, TenantService>();
        services.AddScoped<ICatalogGuard, AllowAllCatalogGuard>();
        var connectionString = ConnectionString(configuration);
        var isolated = string.Equals(
            configuration.GetSection(WebWayCMS.TenancyOptions.SectionName).Get<WebWayCMS.TenancyOptions>()?.Mode,
            "Isolated", StringComparison.OrdinalIgnoreCase);
        if (isolated)
            services.AddDbContext<CatalogDbContext>((sp, options) =>
                Configure(options, sp.GetRequiredService<IScopedTenantConnectionResolver>().Resolve(
                    sp.GetRequiredService<ITenantContext>().TenantId), CatalogDbContext.HistoryTable));
        else
            services.AddDbContext<CatalogDbContext>(options => Configure(options, connectionString, CatalogDbContext.HistoryTable));
        services.AddDbContext<CmsDbContext>((sp, options) =>
        {
            var tenant = sp.GetRequiredService<ITenantContext>().TenantId;
            var tenantConnection = sp.GetRequiredService<IScopedTenantConnectionResolver>().Resolve(tenant);
            Configure(options, tenantConnection, KernelMigrationsDbContext.HistoryTable)
                .AddInterceptors(
                    sp.GetRequiredService<PublicContentChangeInterceptor>(),
                    sp.GetRequiredService<ContentLifecycleTransactionInterceptor>());
        });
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
        services.AddDbContext<TContext>((sp, options) =>
        {
            var tenant = sp.GetRequiredService<ITenantContext>().TenantId;
            var tenantConnection = sp.GetRequiredService<IScopedTenantConnectionResolver>().Resolve(tenant);
            Configure(options, tenantConnection, historyTable);
        });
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

    private static string ConnectionString(IConfiguration configuration)
        => configuration.GetConnectionString("DefaultConnection")
            ?? throw new InvalidOperationException("Connection string 'DefaultConnection' not found.");
}
