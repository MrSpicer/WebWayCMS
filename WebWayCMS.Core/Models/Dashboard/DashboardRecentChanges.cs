namespace WebWayCMS.Models.Dashboard;

/// <summary>
/// The Recent Changes card: the latest changed items of the Content-section types, plus the first Create New link
/// for the empty state (null when there is no Content-section type).
/// </summary>
public sealed record DashboardRecentChanges(IReadOnlyList<DashboardRecentItem> Items, DashboardLink? FirstCreateLink);
