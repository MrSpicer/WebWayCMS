using System.Threading.Channels;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

using WebWayCMS.Data.Services.Logging;

namespace WebWayCMS.Logging;

/// <summary>
/// The bounded, in-memory buffer between a logging-framework adapter and <see cref="LogEntryFlushService"/>.
/// It applies <see cref="DatabaseLoggingOptions.MinimumLevel"/>, refuses anything logged while the store writes
/// (<see cref="LogWriteScope"/>), and drops entries rather than block when <see cref="DatabaseLoggingOptions.QueueLimit"/>
/// is reached (counted in <see cref="DroppedCount"/>). Entries queued before the host starts (startup and migration
/// logs) wait here and are written once the flush service runs.
/// </summary>
public sealed class LogEntryQueue : ILogEntryQueue
{
    private readonly Channel<CmsLogEntry> _channel;
    private readonly LogLevel _minimumLevel;
    private long _dropped;

    public LogEntryQueue(IOptions<DatabaseLoggingOptions> options)
    {
        var value = options?.Value ?? throw new ArgumentNullException(nameof(options));
        _minimumLevel = value.MinimumLevel;
        _channel = Channel.CreateBounded<CmsLogEntry>(new BoundedChannelOptions(value.QueueLimit)
        {
            FullMode = BoundedChannelFullMode.Wait,
            SingleReader = true,
            SingleWriter = false
        });
    }

    /// <summary>How many entries were dropped because the queue was full, since startup.</summary>
    public long DroppedCount => Interlocked.Read(ref _dropped);

    /// <summary>The reading side, for the flush service.</summary>
    public ChannelReader<CmsLogEntry> Reader => _channel.Reader;

    public bool TryEnqueue(CmsLogEntry entry)
    {
        if (entry is null || LogWriteScope.IsActive)
            return false;
        if (entry.Level == LogLevel.None || entry.Level < _minimumLevel)
            return false;
        if (_channel.Writer.TryWrite(entry))
            return true;

        // Full (or completed at shutdown): never block the caller.
        Interlocked.Increment(ref _dropped);
        return false;
    }

    /// <summary>Stops accepting entries; what is already queued can still be read.</summary>
    public void Complete() => _channel.Writer.TryComplete();
}
