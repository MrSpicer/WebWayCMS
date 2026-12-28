using WebWayCMS.Data.Services.Lifecycle;

namespace WebWayCMS.Data.Tests.Lifecycle;

/// <summary>
/// An <see cref="IContentLifecycle"/> that keeps every operation it is asked to run (and whether as the system),
/// and runs the work unless <see cref="DenyReason"/> is set (for every content type, or only <see cref="DenyType"/>).
/// </summary>
internal sealed class CapturingContentLifecycle : IContentLifecycle
{
    public string? DenyReason { get; set; }

    public string? DenyType { get; set; }

    public List<(ContentOperation Operation, bool AsSystem)> Runs { get; } = [];

    public Task<ContentGuardDecision> AuthorizeAsync(ContentOperation operation, CancellationToken ct = default)
        => Task.FromResult(DenyReason == null ? ContentGuardDecision.Allow : ContentGuardDecision.Deny(DenyReason));

    public Task<T> RunAsync<T>(
        ContentOperation operation, Func<CancellationToken, Task<T>> work, Func<string, T> denied, CancellationToken ct = default)
        => Run(operation, false, work, denied, ct);

    public Task<T> RunAsSystemAsync<T>(
        ContentOperation operation, Func<CancellationToken, Task<T>> work, Func<string, T> denied, CancellationToken ct = default)
        => Run(operation, true, work, denied, ct);

    private Task<T> Run<T>(
        ContentOperation operation, bool asSystem, Func<CancellationToken, Task<T>> work, Func<string, T> denied, CancellationToken ct)
    {
        Runs.Add((operation, asSystem));
        return DenyReason == null || (DenyType != null && DenyType != operation.ContentTypeKey)
            ? work(ct)
            : Task.FromResult(denied(DenyReason));
    }
}
