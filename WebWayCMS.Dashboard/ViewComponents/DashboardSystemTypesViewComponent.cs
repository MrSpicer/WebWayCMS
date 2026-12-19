using WebWayCMS.Attributes;
using WebWayCMS.Models.Dashboard;

namespace WebWayCMS.ViewComponents;

/// <summary>A card per other registered type (registries, zone structure, routes, store-only types) with its count. (the /wadmin Dashboard's System section).</summary>
[ContentZoneComponent(
    DisplayName = "System",
    Description = "A card per other registered type (registries, zone structure, routes, store-only types) with its count.",
    Category = "Dashboard",
    IconClass = "fa-cogs",
    Order = 5
)]
public class DashboardSystemTypesViewComponent : DashboardWidgetViewComponent
{
    protected override async Task<object> LoadAsync(IDashboardModel dashboard, object? config, CancellationToken ct)
        => await dashboard.GetSystemTypesAsync(ct);
}
