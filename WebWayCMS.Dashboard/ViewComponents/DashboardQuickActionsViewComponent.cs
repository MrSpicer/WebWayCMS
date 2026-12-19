using WebWayCMS.Attributes;
using WebWayCMS.Models.Dashboard;

namespace WebWayCMS.ViewComponents;

/// <summary>Create New and Manage links for every content type in the navbar's Content menu. (the /wadmin Dashboard's Quick Actions section).</summary>
[ContentZoneComponent(
    DisplayName = "Quick Actions",
    Description = "Create New and Manage links for every content type in the navbar's Content menu.",
    Category = "Dashboard",
    IconClass = "fa-bolt",
    Order = 1
)]
public class DashboardQuickActionsViewComponent : DashboardWidgetViewComponent
{
    protected override async Task<object> LoadAsync(IDashboardModel dashboard, object? config, CancellationToken ct)
        => await dashboard.GetQuickActionsAsync(ct);
}
