namespace WebWayCMS.Data.Services.Lifecycle;

/// <summary>
/// Why the lifecycle gate refused a write of one async flow, for a caller whose service answers a refusal like any other
/// failure (false, or an exception of its own) and that must tell them apart.
/// </summary>
public sealed class LifecycleRefusalScope : IDisposable
{
    private static readonly AsyncLocal<LifecycleRefusalScope?> Ambient = new();

    private readonly LifecycleRefusalScope? _outer = Ambient.Value;

    private LifecycleRefusalScope()
    {
    }

    /// <summary>The reason of the last action refused; null when none was.</summary>
    public string? Reason { get; private set; }

    /// <summary>Collects the refusals of this async flow until it is disposed.</summary>
    public static LifecycleRefusalScope Begin() => Ambient.Value = new LifecycleRefusalScope();

    /// <summary>Tells the open scope, if any, that the gate refused an action.</summary>
    public static void Report(string reason)
    {
        if (Ambient.Value is { } scope)
            scope.Reason = reason;
    }

    /// <summary>
    /// Takes the rest of the calling async method out of the scope: what is refused to lifecycle handlers is not refused to
    /// the caller.
    /// </summary>
    internal static void Leave() => Ambient.Value = null;

    public void Dispose() => Ambient.Value = _outer;
}
