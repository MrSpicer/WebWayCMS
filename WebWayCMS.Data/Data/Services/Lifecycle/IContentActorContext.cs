namespace WebWayCMS.Data.Services.Lifecycle;

/// <summary>Resolves who performs the content action running now.</summary>
public interface IContentActorContext
{
    /// <summary>The system inside a <see cref="UseSystem"/> scope, else the current user (or anonymous).</summary>
    ContentActor Current { get; }

    /// <summary>
    /// Makes the system the actor of everything run on this async flow until the returned handle is disposed.
    /// Nests.
    /// </summary>
    IDisposable UseSystem();
}
