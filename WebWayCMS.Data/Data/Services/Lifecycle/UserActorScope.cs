using System.Security.Claims;

namespace WebWayCMS.Data.Services.Lifecycle;

/// <summary>
/// An async-flow user for work that runs outside a request on a user's behalf (scheduled publishing): inside a scope,
/// the actor and user contexts answer with <see cref="Principal"/> instead of the request's user. The system scope
/// (<see cref="SystemActorScope"/>) still wins over it.
/// </summary>
public static class UserActorScope
{
    private static readonly AsyncLocal<ClaimsPrincipal?> Current = new();

    /// <summary>The principal of the innermost open scope on this async flow; null outside any.</summary>
    public static ClaimsPrincipal? Principal => Current.Value;

    /// <summary>Opens a scope acting as <paramref name="principal"/>; disposing the handle restores the previous one.</summary>
    public static IDisposable Begin(ClaimsPrincipal principal)
    {
        ArgumentNullException.ThrowIfNull(principal);
        var previous = Current.Value;
        Current.Value = principal;
        return new Lease(previous);
    }

    private sealed class Lease : IDisposable
    {
        private readonly ClaimsPrincipal? _previous;

        public Lease(ClaimsPrincipal? previous) => _previous = previous;

        public void Dispose() => Current.Value = _previous;
    }
}
