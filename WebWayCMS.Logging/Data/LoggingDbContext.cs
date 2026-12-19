using Microsoft.EntityFrameworkCore;

using WebWayCMS.Data.EntityConfiguration;

namespace WebWayCMS.Data.DbContexts;

/// <summary>The database log's table, on a context of its own: writing an entry never touches content's change tracker.</summary>
public sealed class LoggingDbContext : DbContext
{
    public const string HistoryTable = "__EFMigrationsHistory_Logging";

    public LoggingDbContext(DbContextOptions<LoggingDbContext> options)
        : base(options)
    {
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
        => modelBuilder.ApplyConfiguration(new LogEntryDTOEntityConfiguration());
}
