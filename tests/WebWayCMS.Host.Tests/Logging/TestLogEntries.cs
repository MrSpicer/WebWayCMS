using Microsoft.Extensions.Logging;

using WebWayCMS.Data.Services.Logging;

namespace WebWayCMS.Host.Tests.Logging;

internal static class TestLogEntries
{
    public static CmsLogEntry At(LogLevel level, string message = "m") =>
        new(DateTimeOffset.UtcNow, level, message, null, null, null, null, null, null, new Dictionary<string, string?>());
}
