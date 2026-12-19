using System.Diagnostics.CodeAnalysis;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Services.Caching;
using WebWayCMS.Data.Services.Lifecycle;

namespace WebWayCMS.Startup;

[ExcludeFromCodeCoverage]
internal static class CmsDatabaseRegistration
{
    /// <summary>The CMS's own contexts with migrations, in the order they are applied.</summary>
    internal static readonly IReadOnlyList<Type> MigrationContexts =
    [
        typeof(KernelMigrationsDbContext),
        typeof(AccountsDbContext),
        typeof(ApiTokensMigrationsDbContext),
        typeof(MediaMigrationsDbContext),
        typeof(ArticlesMigrationsDbContext),
        typeof(ContentBlocksMigrationsDbContext),
        typeof(PageHistoryMigrationsDbContext),
        typeof(EditingAwarenessMigrationsDbContext),
        typeof(LoggingDbContext)
    ];

    internal static void ConfigureDatabaseServices(IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("DefaultConnection")
            ?? throw new InvalidOperationException("Connection string 'DefaultConnection' not found.");

        // Two CmsDbContext instances with different extension sets in one process would otherwise
        // share a stale model — fold the extension types into the model cache key.
        // CmsDbContext has no migrations: the migrations-only contexts below create its tables.
        // The interceptor flags public changes on every save and bumps the cross-host generation
        // stamp at commit (CmsCachingRegistration registers it before this point). The lifecycle interceptor
        // makes the content writes recorded inside a transaction count (or drops them) when it ends.
        services.AddSingleton<ContentLifecycleTransactionInterceptor>();
        services.AddDbContext<CmsDbContext>((sp, options) =>
            options.UseNpgsql(connectionString, b => b.MigrationsHistoryTable(KernelMigrationsDbContext.HistoryTable))
                   .ReplaceService<IModelCacheKeyFactory, CmsModelCacheKeyFactory>()
                   .ConfigureWarnings(w => w.Ignore(
                       // The Site filter is on nodes, versions and content rows, not on the rows that hang off a
                       // version or node by id (relations, page-history snapshots, seed records); those are always
                       // reached through an id that is already in the current site.
                       CoreEventId.PossibleIncorrectRequiredNavigationWithQueryFilterInteractionWarning))
                   .AddInterceptors(
                       sp.GetRequiredService<PublicContentChangeInterceptor>(),
                       sp.GetRequiredService<ContentLifecycleTransactionInterceptor>()));

        // Accounts and the log have contexts of their own. Modules extend the accounts model (API tokens) and migrate
        // their part themselves, so at runtime it legitimately differs from the accounts migrations.
        services.AddDbContext<AccountsDbContext>(options =>
            options.UseNpgsql(connectionString, b => b.MigrationsHistoryTable(AccountsDbContext.HistoryTable))
                   .ReplaceService<IModelCacheKeyFactory, CmsModelCacheKeyFactory>()
                   .ConfigureWarnings(w => w.Ignore(RelationalEventId.PendingModelChangesWarning)));
        AddContext<LoggingDbContext>(LoggingDbContext.HistoryTable);

        AddContext<KernelMigrationsDbContext>(KernelMigrationsDbContext.HistoryTable);
        services.AddSingleton(ApiTokensMigrationsDbContext.ModelExtension);
        AddContext<ApiTokensMigrationsDbContext>(ApiTokensMigrationsDbContext.HistoryTable);
        AddContext<MediaMigrationsDbContext>(MediaMigrationsDbContext.HistoryTable);
        AddContext<ArticlesMigrationsDbContext>(ArticlesMigrationsDbContext.HistoryTable);
        AddContext<ContentBlocksMigrationsDbContext>(ContentBlocksMigrationsDbContext.HistoryTable);
        AddContext<PageHistoryMigrationsDbContext>(PageHistoryMigrationsDbContext.HistoryTable);
        AddContext<EditingAwarenessMigrationsDbContext>(EditingAwarenessMigrationsDbContext.HistoryTable);

        services.AddScoped<IProvisioningLock, PostgresProvisioningLock>();

        void AddContext<TContext>(string historyTable) where TContext : DbContext
            => services.AddDbContext<TContext>(options =>
                options.UseNpgsql(connectionString, b => b.MigrationsHistoryTable(historyTable))
                       .ConfigureWarnings(w => w.Ignore(
                           CoreEventId.PossibleIncorrectRequiredNavigationWithQueryFilterInteractionWarning)));

#if DEBUG
        services.AddDatabaseDeveloperPageExceptionFilter();
#endif
    }
}
