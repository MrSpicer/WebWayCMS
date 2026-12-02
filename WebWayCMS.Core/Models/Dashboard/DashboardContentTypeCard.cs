using WebWayCMS.Data.Services.ContentTypes;

namespace WebWayCMS.Models.Dashboard;

/// <summary>
/// One content type's stat card: its registered plural name and icon, its counts, and its admin list
/// (<see cref="Href"/> is null for a store-only type, which has no /wadmin page).
/// </summary>
public sealed record DashboardContentTypeCard(string Key, string Name, string IconClass, string? Href, ContentTypeCounts Counts);
