namespace WebWayCMS.Data.Services.Lifecycle;

/// <summary>
/// The async-flow flag behind <see cref="IContentActorContext.UseSystem"/>, shared by every actor context so a
/// system scope opened through one is seen by all.
/// </summary>
public static class SystemActorScope
{
    private static readonly AsyncLocal<bool> Active = new();

    /// <summary>Whether a system scope is open on this async flow.</summary>
    public static bool IsActive => Active.Value;

    /// <summary>Opens a system scope; disposing the handle restores the previous state.</summary>
    public static IDisposable Begin()
    {
        var previous = Active.Value;
        Active.Value = true;
        return new Lease(previous);
    }

    private sealed class Lease : IDisposable
    {
        private readonly bool _previous;

        public Lease(bool previous) => _previous = previous;

        public void Dispose() => Active.Value = _previous;
    }
}
