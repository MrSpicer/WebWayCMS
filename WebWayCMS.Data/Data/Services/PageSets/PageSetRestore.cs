using WebWayCMS.Data.Models;

namespace WebWayCMS.Data.Services.PageSets;

/// <summary>An earlier state of a page set to write back as new drafts (see <see cref="IPageSetService.RestoreAsync"/>).</summary>
/// <param name="Current">The set's current drafts, as the caller read and checked them.</param>
/// <param name="Root">The page or page layout version to go back to.</param>
/// <param name="Items">The zone items the earlier state had.</param>
/// <param name="OwnAtTarget">
/// Narrows item versions to those the write variant had of its own in the earlier state. An item outside it goes back
/// to its live fallback instead of being taken off a translated page.
/// </param>
/// <param name="Metadata">The metadata an item can be saved back with today.</param>
/// <param name="Kind">The kind of the change set the new drafts belong to.</param>
/// <param name="Note">The change note.</param>
public sealed record PageSetRestore(
    PageSetState Current,
    IVersionedContent Root,
    List<ContentZoneItemDTO> Items,
    Func<IQueryable<ContentZoneItemDTO>, IQueryable<ContentZoneItemDTO>> OwnAtTarget,
    RestorableMetadata Metadata,
    ChangeSetKind Kind,
    string Note);
