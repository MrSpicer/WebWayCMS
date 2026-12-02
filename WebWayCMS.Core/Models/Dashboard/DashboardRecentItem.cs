using WebWayCMS.Data.Models;

namespace WebWayCMS.Models.Dashboard;

/// <summary>One Recent Changes row: an item's current draft, labelled with its content type's name.</summary>
public sealed record DashboardRecentItem(
    string Title,
    string TypeName,
    string? ChangeNote,
    ContentVersionState State,
    DateTime ChangedUtc,
    bool IsLive,
    string EditHref);
