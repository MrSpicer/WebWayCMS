using WebWayCMS.Attributes;
using WebWayCMS.Models.Dashboard;

namespace WebWayCMS.ViewComponents;

/// <summary>A card per content type in the navbar's Content menu, with total, live, draft and pending counts. (the /wadmin Dashboard's Content section).</summary>
[ContentZoneComponent(
    DisplayName = "Content",
    Description = "A card per content type in the navbar's Content menu, with total, live, draft and pending counts.",
    Category = "Dashboard",
    IconClass = "fa-cubes",
    Order = 3
)]
public class DashboardContentTypesViewComponent : DashboardWidgetViewComponent
{
    protected override async Task<object> LoadAsync(IDashboardModel dashboard, object? config, CancellationToken ct)
        => await dashboard.GetContentTypesAsync(ct);
}
