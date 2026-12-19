using System.Diagnostics.CodeAnalysis;

using Microsoft.EntityFrameworkCore.Design;

using WebWayCMS.Data.DbContexts;

namespace WebWayCMS.Data.DesignTime;

[ExcludeFromCodeCoverage]
public sealed class LoggingDbContextFactory : IDesignTimeDbContextFactory<LoggingDbContext>
{
    public LoggingDbContext CreateDbContext(string[] args)
        => new(DesignTimeOptions.For<LoggingDbContext>(LoggingDbContext.HistoryTable));
}
