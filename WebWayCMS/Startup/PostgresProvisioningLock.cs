using System.Diagnostics.CodeAnalysis;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;

using Npgsql;

using Serilog;

using WebWayCMS.Data.DbContexts;

namespace WebWayCMS.Startup;

/// <summary>
/// The provisioning lock on PostgreSQL: a session advisory lock on an open connection of its own. EF's migration lock
/// covers one context at a time; this one spans them all and everything the boot writes after. The server releases it
/// when the connection ends, however it ends. On another provider (tests) there is nothing to wait for.
/// </summary>
[ExcludeFromCodeCoverage]
internal sealed class PostgresProvisioningLock : IProvisioningLock
{
    // Advisory locks are scoped to a database, so one constant serves every site database on a server.
    private const long Key = 0x57_65_62_57_61_79_01;
    private static readonly TimeSpan Poll = TimeSpan.FromSeconds(1);

    private readonly CmsDbContext _context;

    public PostgresProvisioningLock(CmsDbContext context)
    {
        _context = context ?? throw new ArgumentNullException(nameof(context));
    }

    public async Task<IAsyncDisposable> AcquireAsync(CancellationToken ct = default)
    {
        if (!_context.Database.IsNpgsql())
            return new NpgsqlConnection(); // never opened: nothing is held

        await EnsureDatabaseAsync(ct);

        // Not pooled: a pooled connection outlives its Dispose.
        var settings = new NpgsqlConnectionStringBuilder(_context.Database.GetConnectionString()) { Pooling = false, KeepAlive = 30 };
        var connection = new NpgsqlConnection(settings.ConnectionString);
        try
        {
            await connection.OpenAsync(ct);
            await using var command = connection.CreateCommand();
            command.CommandText = "SELECT pg_try_advisory_lock($1)";
            command.Parameters.Add(new NpgsqlParameter<long> { TypedValue = Key });
            for (var attempt = 0; !(bool)(await command.ExecuteScalarAsync(ct))!; attempt++)
            {
                if (attempt % 30 == 0)
                    Log.ForContext<PostgresProvisioningLock>().Information("Another host is preparing the database; waiting for it to finish.");
                await Task.Delay(Poll, ct);
            }
            return connection;
        }
        catch
        {
            await connection.DisposeAsync();
            throw;
        }
    }

    private async Task EnsureDatabaseAsync(CancellationToken ct)
    {
        var creator = _context.GetService<IRelationalDatabaseCreator>();
        if (await creator.ExistsAsync(ct))
            return;
        try
        {
            await creator.CreateAsync(ct);
        }
        catch (PostgresException ex) when (ex.SqlState is PostgresErrorCodes.DuplicateDatabase or PostgresErrorCodes.UniqueViolation)
        {
            // Another host created it at the same moment.
        }
    }
}
