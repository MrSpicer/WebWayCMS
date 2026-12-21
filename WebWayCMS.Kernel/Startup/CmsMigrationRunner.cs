using System.Diagnostics.CodeAnalysis;

using Microsoft.AspNetCore.Builder;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;

using Npgsql;

using Serilog;

using WebWayCMS.Data.DbContexts;

namespace WebWayCMS.Startup;

[ExcludeFromCodeCoverage]
internal static class CmsMigrationRunner
{
    internal static WebApplication ApplyCmsPendingMigrations(this WebApplication app, bool throwOnError = true)
    {
        if (CmsStartupHelpers.IsSkipped("WEBWAYCMS_SKIP_MIGRATIONS"))
        {
            Log.ForContext(typeof(CmsMigrationRunner)).Information("Skipping CMS migrations due to WEBWAYCMS_SKIP_MIGRATIONS=true");
            return app;
        }

        var logger = Log.ForContext(typeof(CmsMigrationRunner));
        using var scope = app.Services.CreateScope();
        var services = scope.ServiceProvider;
        // Even with throwOnError off: serving from a database of another shape would fail on every request.
        PreBetaDatabaseCheck.ThrowIfPreBeta(services.GetRequiredService<CmsDbContext>());
        try
        {
            // The kernel first, then modules in dependency order, then the host, so
            // every table a foreign key points at exists by then.
            var contributed = services.GetService<CmsMigrationsContextCatalog>()?.Contexts ?? [];
            foreach (var contextType in contributed.Prepend(typeof(KernelMigrationsDbContext)).Prepend(typeof(CatalogDbContext)))
                Migrate(contextType, services, logger);
        }
        catch (Exception ex)
        {
            logger.Error(ex, "An error occurred migrating CMS databases.");
            if (throwOnError) throw;
        }

        return app;
    }

    /// <summary>
    /// Migrates a tenant's database: every context but the catalog's, whose tables only the main database has. Runs in
    /// the tenant's scope.
    /// </summary>
    internal static void MigrateTenant(IServiceProvider services)
    {
        var contributed = services.GetService<CmsMigrationsContextCatalog>()?.Contexts ?? [];
        foreach (var contextType in contributed.Prepend(typeof(KernelMigrationsDbContext))
                     .Where(c => !typeof(ICatalogDbContext).IsAssignableFrom(c)))
            Migrate(contextType, services, Log.ForContext(typeof(CmsMigrationRunner)));
    }

    private static void Migrate(Type contextType, IServiceProvider services, ILogger logger)
    {
        var context = services.GetService(contextType) as DbContext;
        if (context == null)
        {
            logger.Warning("DbContext {Context} not registered; skipping migrations.", contextType.Name);
            return;
        }

        // On a new database the history table doesn't exist yet: Npgsql's history read then runs a SELECT
        // that fails (and EF logs the failure at Error) before it creates the table. Creating the table first
        // keeps a first boot free of those error logs.
        EnsureHistoryTable(context.GetService<IHistoryRepository>(), contextType, logger);

        var pending = context.Database.GetPendingMigrations().ToList();
        if (pending.Count == 0)
        {
            logger.Debug("No pending migrations for {Context}", contextType.Name);
        }
        else
        {
            logger.Information("Applying {Count} migrations for {Context}: {Migrations}", pending.Count, contextType.Name, string.Join(", ", pending));
        }
        context.Database.Migrate();
    }

    private static void EnsureHistoryTable(IHistoryRepository history, Type contextType, ILogger logger)
    {
        // Not guarded by history.Exists(): Npgsql's Exists() reports whether the database exists, not the
        // table. CreateIfNotExists is CREATE TABLE IF NOT EXISTS, so it is a quiet no-op on later boots.
        try
        {
            history.CreateIfNotExists();
        }
        catch (PostgresException ex) when (ex.SqlState is PostgresErrorCodes.UniqueViolation or PostgresErrorCodes.DuplicateTable)
        {
            // Another host created it at the same moment (concurrent CREATE TABLE IF NOT EXISTS races on pg_type).
            logger.Debug("Migrations history table for {Context} was created concurrently.", contextType.Name);
        }
    }

    /// <summary>Whether the database server could not be reached: it may still be starting.</summary>
    internal static bool IsTransientDbStartupException(Exception ex)
    {
        var inner = ex.InnerException;
        while (inner != null)
        {
            if (inner is System.Net.Sockets.SocketException) return true;
            inner = inner.InnerException;
        }
        return false;
    }
}
