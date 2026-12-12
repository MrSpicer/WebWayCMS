using System.Security.Claims;

namespace WebWayCMS.Data.Services.Lifecycle;

/// <summary>Who performs a content action: a signed-in user, an anonymous caller, or the system itself.</summary>
/// <param name="UserId">The user's id; null for the system and for anonymous callers.</param>
/// <param name="Principal">The user's principal (roles, claims); null for the system and for anonymous callers.</param>
/// <param name="IsSystem">
/// True for the CMS's own writes (the content seeder, the registration sync, a zone created on first render);
/// a guard decides whether to allow them like any other actor.
/// </param>
public sealed record ContentActor(Guid? UserId, ClaimsPrincipal? Principal, bool IsSystem)
{
    /// <summary>The CMS acting on its own behalf.</summary>
    public static ContentActor System { get; } = new(null, null, true);

    /// <summary>A caller with no signed-in user.</summary>
    public static ContentActor Anonymous { get; } = new(null, null, false);
}
