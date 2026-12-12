namespace WebWayCMS.Data.Services.Lifecycle;

/// <summary>
/// An <see cref="IContentLifecycle"/> that allows everything and raises nothing: the stand-in for a service built
/// without the gate (unit tests, design time). A configured host always registers <see cref="ContentLifecycle"/>.
/// </summary>
public sealed class PassThroughContentLifecycle : IContentLifecycle
{
    public static PassThroughContentLifecycle Instance { get; } = new();

    private PassThroughContentLifecycle()
    {
    }

    public Task<ContentGuardDecision> AuthorizeAsync(ContentOperation operation, CancellationToken ct = default)
        => Task.FromResult(ContentGuardDecision.Allow);

    public Task<T> RunAsync<T>(
        ContentOperation operation, Func<CancellationToken, Task<T>> work, Func<string, T> denied, CancellationToken ct = default)
        => work(ct);

    public Task<T> RunAsSystemAsync<T>(
        ContentOperation operation, Func<CancellationToken, Task<T>> work, Func<string, T> denied, CancellationToken ct = default)
        => work(ct);
}
