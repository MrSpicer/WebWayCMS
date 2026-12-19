using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Lifecycle;

namespace WebWayCMS.Data.Services.PageSets;

/// <summary>
/// Works on a page set as a whole: a page (or page layout) plus every item in its zone tree. Reads its drafts, tells
/// whether they differ from what is live, returns them to the live state and writes an earlier state back.
/// </summary>
public interface IPageSetService
{
    /// <summary>Returned when the page set does not exist.</summary>
    const string NotFoundMessage = "History entry not found.";

    /// <summary>Returned by <see cref="DiscardUnpublishedChangesAsync"/> for a page that is not live.</summary>
    const string NotPublishedMessage = "This page isn't published, so there is no published state to return to. Use page history instead.";

    /// <summary>
    /// The page's current draft and the current drafts of every item in its zone tree (removed, i.e.
    /// inactive, items included), or null when the page does not exist.
    /// </summary>
    Task<PageSetState?> GetCurrentStateAsync(Guid pageNodeId, CancellationToken ct = default);

    /// <summary><see cref="PageSetEquality.StateToken"/> over the current drafts, or null when the page does not exist.</summary>
    Task<string?> GetDraftStateTokenAsync(Guid pageNodeId, CancellationToken ct = default);

    /// <summary>
    /// Returns the page set to what is live, as new drafts (<see cref="RestoreAsync"/>'s mechanics
    /// with the live state as the target): edited items get their live content and placement back, items
    /// never live (or live as removed) become inactive drafts, and the page's fields return to the
    /// published ones. Nothing is deleted, and the discard is recorded as an entry, so it can be undone.
    /// Refused with <see cref="NotPublishedMessage"/> when the page is not published.
    /// </summary>
    Task<(bool Success, string? ErrorMessage)> DiscardUnpublishedChangesAsync(Guid pageNodeId, CancellationToken ct = default);

    /// <summary>
    /// The pages (among <paramref name="pageNodeIds"/>) whose drafts differ from what is live — the page's
    /// own fields or anything in its zone tree, compared by content. A page that is not published counts
    /// as having unpublished changes.
    /// </summary>
    Task<HashSet<Guid>> GetPagesWithUnpublishedChangesAsync(IEnumerable<Guid> pageNodeIds, CancellationToken ct = default);

    /// <summary>
    /// Writes an earlier state back as new drafts, in one transaction: the root and each item get its content and
    /// placement (equal ones are skipped), and every other item in the tree becomes an inactive draft. Nothing is
    /// published or deleted. The caller runs it inside the lifecycle gate (<see cref="RootOperationAsync"/>).
    /// </summary>
    Task<(bool Success, string? ErrorMessage)> RestoreAsync(PageSetRestore restore, CancellationToken ct = default);

    /// <summary>An action on the set, under its root's content type, for the lifecycle gate.</summary>
    Task<ContentOperation> RootOperationAsync(ContentLifecycleAction action, Guid rootNodeId, CancellationToken ct = default);
}
