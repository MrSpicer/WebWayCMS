using WebWayCMS.Data.Services.Lifecycle;

namespace WebWayCMS.Host.Tests.Lifecycle;

/// <summary>A host's lifecycle guard (allows everything).</summary>
internal sealed class TestLifecycleGuard : IContentLifecycleGuard
{
    public Task<ContentGuardDecision> CheckAsync(ContentLifecycleRequest request, CancellationToken ct = default)
        => Task.FromResult(ContentGuardDecision.Allow);
}
