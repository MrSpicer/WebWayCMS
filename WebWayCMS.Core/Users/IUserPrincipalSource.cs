using System.Security.Claims;

namespace WebWayCMS.Users;

/// <summary>
/// Builds the principal of a user who is not signed in to the current request, for work done in their name (a
/// scheduled publish). Implemented by the module that owns the accounts; a host without one has no users to act for.
/// </summary>
public interface IUserPrincipalSource
{
    /// <summary>
    /// The user's principal with their current roles, or null when the account can't act: missing, locked out
    /// (which a soft delete is) or email not confirmed.
    /// </summary>
    Task<ClaimsPrincipal?> FindAsync(Guid userId, CancellationToken ct = default);
}
