using WebWayCMS.Attributes;
using WebWayCMS.Models.Dashboard;

namespace WebWayCMS.ViewComponents;

/// <summary>CMS route, user and media library summaries. (the /wadmin Dashboard's Site section).</summary>
[ContentZoneComponent(
    DisplayName = "Site",
    Description = "CMS route, user and media library summaries.",
    Category = "Dashboard",
    IconClass = "fa-globe",
    Order = 4
)]
public class DashboardSiteSummaryViewComponent : DashboardWidgetViewComponent
{
    protected override async Task<object> LoadAsync(IDashboardModel dashboard, object? config, CancellationToken ct)
        => await dashboard.GetSiteSummaryAsync(ct);
}
