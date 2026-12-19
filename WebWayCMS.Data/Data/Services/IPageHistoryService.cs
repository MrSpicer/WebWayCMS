using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.PageSets;

namespace WebWayCMS.Data.Services;

/// <summary>
/// Page-set history: an entry (a page plus every active item in its zone tree) after every change to
/// the page set and after every publish, and the operations on those entries (read, compare, preview,
/// revert, delete).
/// </summary>
public interface IPageHistoryService : IPageSetSnapshotSource
{
    /// <summary>Returned by <see cref="RevertAsync"/> when the page set changed since the caller read it.</summary>
    const string StaleStateMessage = "This page or one of its widgets was changed by someone else since you opened it.";

    /// <summary>Returned when a snapshot does not exist (or does not belong to the page).</summary>
    const string NotFoundMessage = "History entry not found.";

    /// <summary>The page size <see cref="ListPageAsync"/> callers default to.</summary>
    const int DefaultPageSize = 50;

    /// <summary>The largest page <see cref="ListPageAsync"/> returns; a larger take is clamped to it.</summary>
    const int MaxPageSize = 200;

    /// <summary>
    /// Records what is live for the page now (a Published entry, see
    /// <see cref="IPageHistoryRecorder.RecordPublishedAsync"/>). Called after every publish.
    /// </summary>
    Task<PageSetSnapshot?> CaptureAsync(Guid pageNodeId, CancellationToken ct = default);

    /// <summary>Records the page's current drafts as a Draft entry (see <see cref="IPageHistoryRecorder.RecordDraftAsync"/>).</summary>
    Task<PageSetSnapshot?> RecordDraftAsync(Guid pageNodeId, string note, CancellationToken ct = default);

    /// <summary>The page's snapshots, newest first, with their items.</summary>
    Task<List<PageSetSnapshot>> ListAsync(Guid pageNodeId, CancellationToken ct = default);

    /// <summary>
    /// One page of <see cref="ListAsync"/>: up to <paramref name="take"/> snapshots after skipping
    /// <paramref name="skip"/>, plus the next-older one when it exists (so the last row can still be diffed
    /// against its predecessor; callers must not show it), and the page's total snapshot count.
    /// <paramref name="skip"/> is clamped to at least 0 and <paramref name="take"/> to 1..<see cref="MaxPageSize"/>.
    /// </summary>
    Task<(List<PageSetSnapshot> Entries, int TotalCount)> ListPageAsync(
        Guid pageNodeId, int skip, int take, CancellationToken ct = default);

    /// <summary>The id of the page's newest snapshot (the first of <see cref="ListAsync"/>), or null when it has none.</summary>
    Task<Guid?> GetLatestIdAsync(Guid pageNodeId, CancellationToken ct = default);

    /// <summary>One snapshot with its items, or null.</summary>
    Task<PageSetSnapshot?> GetAsync(Guid snapshotId, CancellationToken ct = default);

    /// <summary>
    /// The snapshot after <paramref name="snapshot"/> in <see cref="ListAsync"/>'s order (the one recorded
    /// just before it, ties on the timestamp broken the same way), or null.
    /// </summary>
    Task<PageSetSnapshot?> GetPreviousAsync(PageSetSnapshot snapshot, CancellationToken ct = default);

    /// <summary>The page and item versions a snapshot captured, or null when it does not exist.</summary>
    Task<PageSetState?> GetSnapshotStateAsync(Guid snapshotId, CancellationToken ct = default);

    /// <summary>The snapshots that captured <paramref name="versionId"/> (as the page or an item), newest first.</summary>
    Task<List<PageSetSnapshot>> GetSnapshotsReferencingVersionAsync(Guid versionId, CancellationToken ct = default);

    /// <summary>Deletes the snapshot record only; the versions it referenced are kept.</summary>
    Task<bool> DeleteAsync(Guid snapshotId, CancellationToken ct = default);

    /// <summary>
    /// Restores the page set to <paramref name="snapshotId"/> as new drafts, in one transaction: the page
    /// and each captured item get the captured content and placement (items already equal are skipped),
    /// and every other item in the tree becomes an inactive draft. Nothing is published or deleted; the
    /// revert is itself recorded as an entry. Refused with <see cref="StaleStateMessage"/> when the drafts
    /// no longer match <paramref name="expectedStateToken"/>.
    /// </summary>
    Task<(bool Success, string? ErrorMessage)> RevertAsync(
        Guid snapshotId, string expectedStateToken, RestorableMetadata restorableMetadata, CancellationToken ct = default);
}
