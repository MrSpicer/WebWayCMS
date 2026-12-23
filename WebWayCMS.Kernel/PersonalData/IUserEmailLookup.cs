namespace WebWayCMS.PersonalData;

/// <summary>
/// Resolves a user's email address by id for a contributor that must remove it from its data before the Identity
/// user is deleted (e.g. log rows written before emails were replaced by ids).
/// </summary>
public interface IUserEmailLookup
{
    /// <summary>The user's email address, or null when the user does not exist or has none.</summary>
    Task<string?> FindEmailAsync(string userId, CancellationToken ct = default);
}
