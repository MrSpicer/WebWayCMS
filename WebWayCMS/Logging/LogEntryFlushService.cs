using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

using WebWayCMS.Data.Services.Logging;

namespace WebWayCMS.Logging;

/// <summary>
/// Writes the <see cref="LogEntryQueue"/> to the <see cref="ILogEntryStore"/> every
/// <see cref="DatabaseLoggingOptions.FlushInterval"/>, in batches of at most <see cref="DatabaseLoggingOptions.BatchSize"/>,
/// each in its own DI scope and inside <see cref="LogWriteScope"/> (so whatever the write itself logs is never queued).
/// A failed write drops its batch and is reported once per failure streak on <see cref="Console.Error"/> (not through
/// the logging framework, which would loop back here); logging never fails the application. On shutdown the queue is
/// closed and drained.
/// </summary>
public class LogEntryFlushService : BackgroundService
{
    private readonly LogEntryQueue _queue;
    private readonly IServiceScopeFactory _scopes;
    private readonly TimeSpan _interval;
    private readonly int _batchSize;
    private readonly TextWriter _errors;
    private bool _failing;
    private long _reportedDropped;

    public LogEntryFlushService(LogEntryQueue queue, IServiceScopeFactory scopes, IOptions<DatabaseLoggingOptions> options)
        : this(queue, scopes, options, Console.Error)
    {
    }

    internal LogEntryFlushService(
        LogEntryQueue queue, IServiceScopeFactory scopes, IOptions<DatabaseLoggingOptions> options, TextWriter errors)
    {
        _queue = queue ?? throw new ArgumentNullException(nameof(queue));
        _scopes = scopes ?? throw new ArgumentNullException(nameof(scopes));
        var value = options?.Value ?? throw new ArgumentNullException(nameof(options));
        _interval = value.FlushInterval;
        _batchSize = value.BatchSize;
        _errors = errors ?? throw new ArgumentNullException(nameof(errors));
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await DelayAsync(_interval, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }

            await FlushAsync(CancellationToken.None);
        }

        _queue.Complete();
        await FlushAsync(CancellationToken.None);
    }

    /// <summary>Waits for the next flush. Virtual so tests can drive the loop.</summary>
    protected virtual Task DelayAsync(TimeSpan interval, CancellationToken ct) => Task.Delay(interval, ct);

    /// <summary>Writes everything queued, batch by batch.</summary>
    internal async Task FlushAsync(CancellationToken ct)
    {
        ReportDrops();
        var batch = new List<CmsLogEntry>(_batchSize);
        while (true)
        {
            batch.Clear();
            while (batch.Count < _batchSize && _queue.Reader.TryRead(out var entry))
                batch.Add(entry);
            if (batch.Count == 0)
                return;
            await WriteBatchAsync(batch.ToArray(), ct);
        }
    }

    private async Task WriteBatchAsync(IReadOnlyList<CmsLogEntry> batch, CancellationToken ct)
    {
        using var writing = LogWriteScope.Enter();
        try
        {
            await using var scope = _scopes.CreateAsyncScope();
            var store = scope.ServiceProvider.GetRequiredService<ILogEntryStore>();
            await store.WriteAsync(batch, ct);
            if (_failing)
            {
                _failing = false;
                _errors.WriteLine("[WebWayCMS] Database logging recovered.");
            }
        }
        catch (Exception ex)
        {
            if (!_failing)
            {
                _failing = true;
                _errors.WriteLine(
                    $"[WebWayCMS] Database logging could not write {batch.Count} log entries; dropping entries until "
                    + $"the store recovers. {ex.GetType().Name}: {ex.Message}");
            }
        }
    }

    private void ReportDrops()
    {
        var dropped = _queue.DroppedCount;
        if (dropped == _reportedDropped)
            return;
        _errors.WriteLine(
            $"[WebWayCMS] Database logging queue was full; {dropped - _reportedDropped} log entries were dropped.");
        _reportedDropped = dropped;
    }
}
