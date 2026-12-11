namespace WebWayCMS.Data.Services.Logging;

/// <summary>
/// The entry point of database logging: a logging-framework adapter hands every event here and nothing else.
/// The queue applies the configured minimum level and buffers the entries for a background writer, so
/// <see cref="TryEnqueue"/> never blocks and never throws.
/// </summary>
public interface ILogEntryQueue
{
    /// <summary>
    /// Queues <paramref name="entry"/> for the store. False when it was not queued: below the minimum level,
    /// logged while the store itself writes (<see cref="LogWriteScope"/>), the queue is full, or it was shut down.
    /// </summary>
    bool TryEnqueue(CmsLogEntry entry);
}
