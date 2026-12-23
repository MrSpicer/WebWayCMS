namespace WebWayCMS.Accounts.PersonalData;

/// <summary>The outcome of a personal data erasure.</summary>
/// <param name="Success">True when every database was erased and the account removed.</param>
/// <param name="Pending">True when at least one tenant database could not be reached; the attempt is retried.</param>
/// <param name="PendingTenants">The tenant databases that could not be reached.</param>
/// <param name="ErrorMessage">Why the erasure did not finish, or null.</param>
public sealed record PersonalDataEraseResult(
    bool Success,
    bool Pending,
    IReadOnlyList<Guid> PendingTenants,
    string? ErrorMessage = null)
{
    public static PersonalDataEraseResult Ok() => new(true, false, [], null);

    public static PersonalDataEraseResult Incomplete(IReadOnlyList<Guid> pendingTenants, string errorMessage)
        => new(false, true, pendingTenants, errorMessage);

    public static PersonalDataEraseResult Failed(string errorMessage) => new(false, false, [], errorMessage);
}
