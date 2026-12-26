namespace WebWayCMS.Data.Services.Lifecycle;

public static class ContentLifecycleExtensions
{
    /// <summary>
    /// Asks the gate for one item of a cascade: null when the current actor may perform <paramref name="operation"/>, else why
    /// not. Inside a user's running action a refusal throws <see cref="ContentLifecycleDeniedException"/> instead, so the whole
    /// action is refused and rolled back. The system's cascades are not asked. For writes that go straight to a store; a
    /// write through a gated service is checked by that service's own run.
    /// </summary>
    public static Task<string?> CheckItemAsync(this IContentLifecycle lifecycle, ContentOperation operation, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(lifecycle);
        return lifecycle.RunAsync(operation, _ => Task.FromResult<string?>(null), reason => (string?)reason, ct);
    }
}
