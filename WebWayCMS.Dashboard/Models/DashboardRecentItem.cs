using WebWayCMS.Data.Models;

namespace WebWayCMS.Models.Dashboard;

/// <summary>
/// One Recent Changes row: an item's current draft, labelled with its content type's name and the variant the
/// draft belongs to (the row's tag; the edit link carries its segment).
/// </summary>
public sealed record DashboardRecentItem(
    string Title,
    string TypeName,
    string? ChangeNote,
    ContentVersionState State,
    DateTime ChangedUtc,
    bool IsLive,
    string EditHref,
    string Culture = "",
    string Segment = "");
