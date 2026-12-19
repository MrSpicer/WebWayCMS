namespace WebWayCMS.Data.Services.Users;

/// <summary>
/// Credentials a module issues to users besides their sign-in (API tokens). User administration asks every
/// registered source, so ending a user's access ends these too without knowing the module. Runs on the request's
/// scope and the accounts' context, inside the caller's transaction when there is one.
/// </summary>
public interface IUserCredentialSource
{
    /// <summary>How many of the user's credentials work now.</summary>
    Task<int> CountActiveAsync(string userId, CancellationToken ct = default);

    /// <summary>
    /// Revokes every credential of the user for good (restoring the user does not bring them back) and returns how
    /// many. Called when an Admin asks for it and when the user is soft-deleted; a failure fails that action.
    /// </summary>
    Task<int> RevokeAllAsync(string userId, CancellationToken ct = default);
}
