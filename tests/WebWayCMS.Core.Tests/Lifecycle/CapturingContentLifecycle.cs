using WebWayCMS.Data.Services.Lifecycle;

namespace WebWayCMS.Core.Tests.Lifecycle;

/// <summary>
/// An <see cref="IContentLifecycle"/> that keeps every operation it is asked about, and allows or runs it unless
/// <see cref="DenyReason"/> is set (for every action, or only those in <see cref="DenyOnly"/>).
/// </summary>
internal sealed class CapturingContentLifecycle : IContentLifecycle
{
    public string? DenyReason { get; set; }

    public HashSet<ContentLifecycleAction>? DenyOnly { get; set; }

    public List<ContentOperation> Authorized { get; } = [];

    public List<ContentOperation> Runs { get; } = [];

    public Task<ContentGuardDecision> AuthorizeAsync(ContentOperation operation, CancellationToken ct = default)
    {
        Authorized.Add(operation);
        return Task.FromResult(Denies(operation) ? ContentGuardDecision.Deny(DenyReason!) : ContentGuardDecision.Allow);
    }

    public Task<T> RunAsync<T>(
        ContentOperation operation, Func<CancellationToken, Task<T>> work, Func<string, T> denied, CancellationToken ct = default)
    {
        Runs.Add(operation);
        return Denies(operation) ? Task.FromResult(denied(DenyReason!)) : work(ct);
    }

    public Task<T> RunAsSystemAsync<T>(
        ContentOperation operation, Func<CancellationToken, Task<T>> work, Func<string, T> denied, CancellationToken ct = default)
        => RunAsync(operation, work, denied, ct);

    private bool Denies(ContentOperation operation)
        => DenyReason != null && (DenyOnly == null || DenyOnly.Contains(operation.Action));
}
