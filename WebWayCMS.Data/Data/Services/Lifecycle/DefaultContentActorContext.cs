namespace WebWayCMS.Data.Services.Lifecycle;

/// <summary>
/// The <see cref="IContentActorContext"/> used when no identity host supplies one: the system inside a
/// <see cref="UseSystem"/> scope, else anonymous.
/// </summary>
public sealed class DefaultContentActorContext : IContentActorContext
{
    public ContentActor Current => SystemActorScope.IsActive ? ContentActor.System : ContentActor.Anonymous;

    public IDisposable UseSystem() => SystemActorScope.Begin();
}
