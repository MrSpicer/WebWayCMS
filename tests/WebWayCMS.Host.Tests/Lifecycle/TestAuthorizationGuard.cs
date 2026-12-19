using WebWayCMS.Data.Services.Lifecycle;

namespace WebWayCMS.Host.Tests.Lifecycle;

/// <summary>A host's authorization guard (allows everything).</summary>
internal sealed class TestAuthorizationGuard : IContentAuthorizationGuard
{
    public Task<ContentGuardDecision> CheckAsync(ContentLifecycleRequest request, CancellationToken ct = default)
        => Task.FromResult(ContentGuardDecision.Allow);
}
