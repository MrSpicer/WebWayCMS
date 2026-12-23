using WebWayCMS.Data.Models;

namespace WebWayCMS.Data.Services.RecycleBin;

/// <summary>
/// The recycle bin's storage: moves deleted items into it. A deleted item is kept whole (its versions, relations and
/// history), out of every read, until it is restored or purged.
/// </summary>
public interface IRecycleBinStore
{
    /// <summary>
    /// Moves an item and what goes with it to the bin as one entry: marks every member deleted, removes their route rows,
    /// and records one <c>Deleted</c> change per member. Members already deleted (in an entry of their own) are left out.
    /// Null when the item (<paramref name="members"/>' depth 0) is not there or already deleted. Saves, but opens no
    /// transaction: the caller's delete runs in one.
    /// </summary>
    Task<RecycleBinEntryDTO?> MoveAsync(IReadOnlyList<RecycleBinMember> members, CancellationToken ct = default);

    /// <summary>The entry <paramref name="entryId"/> of the current site with its members, or null.</summary>
    Task<RecycleBinEntryDTO?> GetAsync(Guid entryId, CancellationToken ct = default);

    /// <summary>
    /// The parent the entry's item had when it was deleted (its containment parent), or null for a top-level item or a
    /// translation.
    /// </summary>
    Task<Guid?> GetParentAsync(RecycleBinEntryDTO entry, CancellationToken ct = default);

    /// <summary>
    /// Brings an entry back whole, as unpublished drafts (<see cref="IRecycleBinWriter"/>): every member, in every
    /// variant it has, or the one translation. Refused while the item's parent is in the bin, while a translation's item
    /// is, or while the translation was started again; when the parent is gone it needs <paramref name="newParent"/>. A
    /// slug a sibling took while the item was in the bin gets a suffix (<c>about-2</c>), said in the notice. Saves, but
    /// opens no transaction: the caller runs it in one.
    /// </summary>
    Task<RecycleBinRestoreResult> RestoreAsync(Guid entryId, RestoredParent? newParent = null, CancellationToken ct = default);

    /// <summary>A page of the site's entries, newest first.</summary>
    Task<RecycleBinPage> ListAsync(RecycleBinListQuery query, CancellationToken ct = default);

    /// <summary>The ids of the site's entries deleted before <paramref name="deletedBefore"/> (all of them when null), oldest first.</summary>
    Task<IReadOnlyList<Guid>> ListIdsAsync(DateTime? deletedBefore = null, CancellationToken ct = default);

    /// <summary>The content types of the site's entries, for a filter.</summary>
    Task<IReadOnlyList<string>> ListContentTypesAsync(CancellationToken ct = default);

    /// <summary>
    /// Up to <paramref name="take"/> items of <paramref name="contentTypes"/> of the current site that are not in the bin, by
    /// title: where a restore may place an entry whose parent is gone.
    /// </summary>
    Task<IReadOnlyList<RecycleBinParentOption>> ListParentOptionsAsync(
        IReadOnlyCollection<string> contentTypes, int take, CancellationToken ct = default);

    /// <summary>The item <paramref name="nodeId"/> of the current site, deleted or not; null when there is none.</summary>
    Task<ContentNode?> GetNodeAsync(Guid nodeId, CancellationToken ct = default);

    /// <summary>The content type of each of the entry's member nodes that still exists.</summary>
    Task<IReadOnlyDictionary<Guid, string>> GetMemberTypesAsync(RecycleBinEntryDTO entry, CancellationToken ct = default);

    /// <summary>
    /// Purges a translation's entry: its versions are deleted for good through the type's store, then the entry. Refused
    /// when the type is not installed (the entry stays). Joins the caller's transaction.
    /// </summary>
    Task<(bool Success, string? ErrorMessage)> PurgeVariantAsync(RecycleBinEntryDTO entry, CancellationToken ct = default);

    /// <summary>Removes the entry row, once its members were deleted for good, and records the item as purged.</summary>
    Task RemoveAsync(RecycleBinEntryDTO entry, CancellationToken ct = default);
}
