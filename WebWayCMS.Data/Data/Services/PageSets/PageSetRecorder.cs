namespace WebWayCMS.Data.Services.PageSets;

/// <inheritdoc cref="IPageSetRecorder"/>
public sealed class PageSetRecorder : IPageSetRecorder
{
    private readonly Serilog.ILogger _logger = Serilog.Log.ForContext<PageSetRecorder>();
    private readonly IReadOnlyList<IPageSetChangeHandler> _handlers;

    public PageSetRecorder(IEnumerable<IPageSetChangeHandler> handlers)
        => _handlers = (handlers ?? throw new ArgumentNullException(nameof(handlers))).ToList();

    public Task RecordDraftAsync(Guid rootNodeId, string note, CancellationToken ct = default)
        => TellAsync(rootNodeId, h => h.DraftChangedAsync(rootNodeId, note, ct));

    public Task RecordPublishedAsync(Guid rootNodeId, CancellationToken ct = default)
        => TellAsync(rootNodeId, h => h.PublishedAsync(rootNodeId, ct));

    /// <summary>The write already committed, so a handler that fails is logged and the next one still runs.</summary>
    private async Task TellAsync(Guid rootNodeId, Func<IPageSetChangeHandler, Task> tell)
    {
        foreach (var handler in _handlers)
        {
            try
            {
                await tell(handler);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.Error(ex, "Page set change handler {Handler} failed for {RootNodeId}", handler.GetType().Name, rootNodeId);
            }
        }
    }
}
