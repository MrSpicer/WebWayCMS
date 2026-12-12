using WebWayCMS.Data.Services.Lifecycle;

namespace WebWayCMS.Data.Tests.Lifecycle;

/// <summary>A lifecycle handler that keeps every event it is given.</summary>
internal sealed class RecordingLifecycleHandler : IContentLifecycleHandler
{
    public List<ContentLifecycleEvent> Events { get; } = [];

    public Task HandleAsync(ContentLifecycleEvent lifecycleEvent, CancellationToken ct = default)
    {
        Events.Add(lifecycleEvent);
        return Task.CompletedTask;
    }
}
