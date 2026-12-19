using Microsoft.Extensions.Logging;

namespace WebWayCMS.Logging;

/// <summary>
/// Database logging settings, bound from the "DatabaseLogging" configuration section. Log events at or above
/// <see cref="MinimumLevel"/> are queued (at most <see cref="QueueLimit"/>; more are dropped) and written to the
/// <see cref="Data.Services.Logging.ILogEntryStore"/> every <see cref="FlushInterval"/>, at most
/// <see cref="BatchSize"/> per write. The logging framework's own minimum level still applies first, so a level
/// below it never reaches the queue. Checked at startup (<see cref="IsValid"/>).
/// </summary>
public sealed class DatabaseLoggingOptions
{
    /// <summary>Configuration section name.</summary>
    public const string SectionName = "DatabaseLogging";

    /// <summary>Largest accepted <see cref="BatchSize"/>.</summary>
    public const int MaxBatchSize = 10_000;

    /// <summary>Largest accepted <see cref="QueueLimit"/>.</summary>
    public const int MaxQueueLimit = 1_000_000;

    /// <summary>Shortest accepted <see cref="FlushInterval"/>.</summary>
    public static readonly TimeSpan MinFlushInterval = TimeSpan.FromMilliseconds(100);

    /// <summary>Longest accepted <see cref="FlushInterval"/>.</summary>
    public static readonly TimeSpan MaxFlushInterval = TimeSpan.FromMinutes(1);

    /// <summary>Whether log events are written to the store. Defaults to true.</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>The lowest level written to the store. Defaults to <see cref="LogLevel.Warning"/>.</summary>
    public LogLevel MinimumLevel { get; set; } = LogLevel.Warning;

    /// <summary>The most entries written in one store write. Defaults to 100.</summary>
    public int BatchSize { get; set; } = 100;

    /// <summary>How often queued entries are written. Defaults to 2 seconds.</summary>
    public TimeSpan FlushInterval { get; set; } = TimeSpan.FromSeconds(2);

    /// <summary>The most entries waiting to be written; entries past it are dropped. Defaults to 10 000.</summary>
    public int QueueLimit { get; set; } = 10_000;

    /// <summary>Whether every value is usable: a real level, and the sizes and interval within their bounds.</summary>
    public bool IsValid() =>
        Enum.IsDefined(MinimumLevel) && MinimumLevel != LogLevel.None
        && BatchSize is >= 1 and <= MaxBatchSize
        && QueueLimit is >= 1 and <= MaxQueueLimit
        && FlushInterval >= MinFlushInterval && FlushInterval <= MaxFlushInterval;
}
