using WebWayCMS.Data.Models;

namespace WebWayCMS.Data.Services;

/// <summary>
/// A page set's root — a page (<see cref="PageDTO"/>) or a page layout (<see cref="PageLayoutDTO"/>) — and its zone-tree
/// items, as of a snapshot or as current drafts.
/// </summary>
public sealed record PageSetState(IVersionedContent Page, List<ContentZoneItemDTO> Items);
