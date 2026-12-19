namespace WebWayCMS.Data.Services.Lifecycle;

/// <summary>
/// The kernel's own lifecycle guard, registered in every host: asks each <see cref="IContentAuthorizationGuard"/> (the
/// first refusal wins) and, when a host registers none, refuses every actor but the system. A host without the admin
/// therefore fails closed instead of letting any request write content.
/// </summary>
public sealed class AuthorizationLifecycleGuard : IContentLifecycleGuard
{
    private readonly IReadOnlyList<IContentAuthorizationGuard> _guards;

    public AuthorizationLifecycleGuard(IEnumerable<IContentAuthorizationGuard> guards)
    {
        _guards = (guards ?? throw new ArgumentNullException(nameof(guards))).ToList();
    }

    public async Task<ContentGuardDecision> CheckAsync(ContentLifecycleRequest request, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (_guards.Count == 0)
            return request.Actor.IsSystem
                ? ContentGuardDecision.Allow
                : ContentGuardDecision.Deny(ContentLifecycle.DeniedMessage(request.Action));

        foreach (var guard in _guards)
        {
            var decision = await guard.CheckAsync(request, ct);
            if (!decision.Allowed)
                return decision;
        }
        return ContentGuardDecision.Allow;
    }
}
