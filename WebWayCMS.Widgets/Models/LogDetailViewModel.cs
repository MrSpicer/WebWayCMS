using WebWayCMS.Data.Services.Logging;

namespace WebWayCMS.Widgets.Models;

/// <summary>One log entry (the Log Viewer widget on its <c>entry/{logId:long}</c> route).</summary>
public sealed class LogDetailViewModel
{
    /// <summary>The entry, or null when it does not exist.</summary>
    public StoredLogEntry? Entry { get; init; }

    /// <summary>The Logs page URL to go back to; empty for a Single item.</summary>
    public string ListUrl { get; init; } = string.Empty;
}
