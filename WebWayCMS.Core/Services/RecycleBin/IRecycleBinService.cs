using WebWayCMS.Data.Services.RecycleBin;

namespace WebWayCMS.Services.RecycleBin;

/// <summary>
/// The recycle bin for the admin and MCP: lists what the user may restore or purge, and brings entries back or deletes them
/// for good, each through the lifecycle gate (<c>RestoreDeleted</c>, <c>Purge</c>) and in one transaction.
/// </summary>
public interface IRecycleBinService
{
    /// <summary>
    /// A page of the site's entries, newest first. Inside <c>IContentPermissionFilters.Use()</c> only those the user may
    /// restore or purge (or created).
    /// </summary>
    Task<RecycleBinPage> ListAsync(RecycleBinListQuery query, CancellationToken ct = default);

    /// <summary>The content types in the site's bin, for a filter.</summary>
    Task<IReadOnlyList<string>> ListContentTypesAsync(CancellationToken ct = default);

    /// <summary>
    /// Brings an entry back as unpublished drafts. <paramref name="newParent"/> places it when its parent is gone
    /// (<see cref="RecycleBinRestoreResult.NeedsParent"/> asks for one); it must be an item of the site the type may sit
    /// under, outside the entry, or the root when the type needs no parent.
    /// </summary>
    Task<RecycleBinRestoreResult> RestoreAsync(Guid entryId, RestoredParent? newParent = null, CancellationToken ct = default);

    /// <summary>
    /// Whether the entry's parent is gone, and if so where it may go instead (at most <paramref name="take"/> items);
    /// <see cref="RecycleBinRestoreOptions.None"/> for an entry that needs no choice or is not in the bin.
    /// </summary>
    Task<RecycleBinRestoreOptions> GetRestoreOptionsAsync(Guid entryId, int take = 200, CancellationToken ct = default);

    /// <summary>Deletes an entry for good.</summary>
    Task<(bool Success, string? ErrorMessage)> PurgeAsync(Guid entryId, CancellationToken ct = default);

    /// <summary>
    /// Deletes for good every entry of the site deleted before <paramref name="deletedBefore"/> (all of them when null), one
    /// by one: an entry that is refused or fails stays. Returns how many went and how many stayed.
    /// </summary>
    Task<(int Purged, int Kept)> EmptyAsync(DateTime? deletedBefore = null, CancellationToken ct = default);
}
