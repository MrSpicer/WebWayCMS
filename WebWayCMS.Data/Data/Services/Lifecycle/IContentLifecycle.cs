namespace WebWayCMS.Data.Services.Lifecycle;

/// <summary>
/// The one gate every content action passes: registered <see cref="IContentLifecycleGuard"/>s are asked before it
/// runs, registered <see cref="IContentLifecycleHandler"/>s are told after it committed.
/// </summary>
public interface IContentLifecycle
{
    /// <summary>
    /// Asks every guard whether the current actor may perform <paramref name="operation"/> (for a caller that wants
    /// to refuse early, e.g. with a 403). The action itself is checked again when it runs.
    /// </summary>
    Task<ContentGuardDecision> AuthorizeAsync(ContentOperation operation, CancellationToken ct = default);

    /// <summary>
    /// Runs <paramref name="work"/> as the action <paramref name="operation"/> by the current actor. Inside an
    /// action already running on this async flow it is part of that action, and its writes join that action's event: for a
    /// user, the guards are asked when it names another item or action, and a refusal throws
    /// <see cref="ContentLifecycleDeniedException"/> to refuse the whole action. Otherwise every guard is asked first — a refusal
    /// returns <paramref name="denied"/>(reason) without running <paramref name="work"/> — and once it returned, one
    /// <see cref="ContentLifecycleEvent"/> with every write it committed goes to the handlers.
    /// </summary>
    Task<T> RunAsync<T>(
        ContentOperation operation,
        Func<CancellationToken, Task<T>> work,
        Func<string, T> denied,
        CancellationToken ct = default);

    /// <summary><see cref="RunAsync{T}"/> with the system as the actor (for the CMS's own writes).</summary>
    Task<T> RunAsSystemAsync<T>(
        ContentOperation operation,
        Func<CancellationToken, Task<T>> work,
        Func<string, T> denied,
        CancellationToken ct = default);
}
