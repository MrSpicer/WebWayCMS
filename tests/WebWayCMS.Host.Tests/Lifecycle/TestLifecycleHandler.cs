using WebWayCMS.Data.Services.Lifecycle;

namespace WebWayCMS.Host.Tests.Lifecycle;

/// <summary>A host's lifecycle handler (does nothing).</summary>
internal sealed class TestLifecycleHandler : IContentLifecycleHandler
{
    public Task HandleAsync(ContentLifecycleEvent lifecycleEvent, CancellationToken ct = default) => Task.CompletedTask;
}
