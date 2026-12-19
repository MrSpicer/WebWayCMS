using WebWayCMS.Data.DbContexts;

namespace WebWayCMS.Data.Tests;

internal static partial class TestContexts
{
    public static LoggingDbContext Logging(string db) =>
        new(Options<LoggingDbContext>(db));
}
