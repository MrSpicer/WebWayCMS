using WebWayCMS.Attributes;
using WebWayCMS.Models.Dashboard;

namespace WebWayCMS.ViewComponents;

/// <summary>The latest changed items of the Content menu's types, with their status and an Edit link. (the /wadmin Dashboard's Recent Changes section).</summary>
[ContentZoneComponent(
    DisplayName = "Recent Changes",
    Description = "The latest changed items of the Content menu's types, with their status and an Edit link.",
    Category = "Dashboard",
    IconClass = "fa-history",
    Order = 2
)]
public class DashboardRecentChangesViewComponent : DashboardWidgetViewComponent
{
    protected override async Task<object> LoadAsync(IDashboardModel dashboard, CancellationToken ct)
        => await dashboard.GetRecentChangesAsync(ct);
}
