using System.Data;
using System.Data.Common;
using System.Diagnostics.CodeAnalysis;

using Microsoft.EntityFrameworkCore;

using WebWayCMS.Data.DbContexts;

namespace WebWayCMS.Startup;

/// <summary>
/// Recognizes a CMS database from before each module had its own migrations: one history table for everything. Its
/// tables have the same names, so the baselines would fail halfway through; nothing may be migrated over it.
/// </summary>
[ExcludeFromCodeCoverage]
internal static class PreBetaDatabaseCheck
{
    internal const string Message =
        "This database was created by a WebWayCMS version from before the beta and can't be upgraded: its '__EFMigrationsHistory' " +
        "table holds an 'InitialCreate' migration. Nothing was changed. Point ConnectionStrings:DefaultConnection at a new, empty database.";

    internal static void ThrowIfPreBeta(CmsDbContext context)
    {
        var connection = context.Database.GetDbConnection();
        var opened = connection.State != ConnectionState.Open;
        if (opened)
            connection.Open();
        try
        {
            // A host may keep its own tables and history here, so the CMS's own tables must be there as well.
            if (HasTable(connection, "__EFMigrationsHistory") && HasTable(connection, "ContentNodes")
                && !HasTable(connection, KernelMigrationsDbContext.HistoryTable)
                && Count(connection, "SELECT COUNT(*) FROM \"__EFMigrationsHistory\" WHERE \"MigrationId\" LIKE '%InitialCreate'") > 0)
                throw new InvalidOperationException(Message);
        }
        finally
        {
            if (opened)
                connection.Close();
        }
    }

    private static bool HasTable(DbConnection connection, string name)
        => Count(connection, $"SELECT COUNT(*) FROM information_schema.tables WHERE table_name = '{name}'") > 0;

    private static long Count(DbConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        return Convert.ToInt64(command.ExecuteScalar());
    }
}
