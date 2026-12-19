using Microsoft.Extensions.Logging;

namespace WebWayCMS.Widgets.Models;

/// <summary>The Log Viewer widget's list filters, as read from the request query.</summary>
/// <param name="Level">Only entries at this level or above.</param>
/// <param name="From">Only entries at or after this instant.</param>
/// <param name="To">Only entries at or before this instant.</param>
/// <param name="Text">Text matched against the message, exception and category.</param>
public sealed record LogFilter(LogLevel? Level, DateTimeOffset? From, DateTimeOffset? To, string? Text)
{
    /// <summary>No filter.</summary>
    public static LogFilter None { get; } = new(null, null, null, null);

    /// <summary>Whether any filter is set.</summary>
    public bool IsActive => Level != null || From != null || To != null || Text != null;
}
