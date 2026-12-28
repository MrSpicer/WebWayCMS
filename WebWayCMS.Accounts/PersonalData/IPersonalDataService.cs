using WebWayCMS.PersonalData;

namespace WebWayCMS.Accounts.PersonalData;

/// <summary>
/// A user's personal data: export and erasure across the catalog and every tenant database, the permission checks that
/// span every site the user's data reaches, and the scheduled publishes an erasure cancels.
/// </summary>
public interface IPersonalDataService
{
    /// <summary>The user's data from every contributor; null when no such user exists.</summary>
    Task<PersonalDataExport?> ExportAsync(string userId, CancellationToken ct = default);

    /// <summary>
    /// Erases the user: locks the account, revokes its tokens, erases every tenant database (one transaction each), then
    /// clears the catalog and deletes the Identity user. A tenant that can't be reached leaves the erasure pending.
    /// </summary>
    Task<PersonalDataEraseResult> EraseAsync(string userId, CancellationToken ct = default);

    /// <summary>Retries every pending erasure; returns how many finished.</summary>
    Task<int> RetryPendingAsync(CancellationToken ct = default);

    /// <summary>The scheduled publishes set by <paramref name="userId"/> across all tenants (what an erase cancels).</summary>
    Task<IReadOnlyList<PersonalDataScheduledPublish>> ListScheduledPublishesAsync(string userId, CancellationToken ct = default);

    /// <summary>Whether <paramref name="actorId"/> may export <paramref name="userId"/>: the export permission on every site the data spans.</summary>
    Task<bool> CanExportAsync(string actorId, string userId, CancellationToken ct = default);

    /// <summary>Whether <paramref name="actorId"/> may purge <paramref name="userId"/>: the purge permission on every site the data spans, or the user has access to.</summary>
    Task<bool> CanPurgeAsync(string actorId, string userId, CancellationToken ct = default);
}
