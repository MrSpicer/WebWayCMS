using WebWayCMS.Attributes;
using WebWayCMS.Models.Dashboard;

namespace WebWayCMS.ViewComponents;

/// <summary>The latest changed items of the Content menu's types, with their status and an Edit link. (the /wadmin Dashboard's Recent Changes section).</summary>
[ContentZoneComponent(
    DisplayName = "Recent Changes",
    Description = "The latest changed items of the Content menu's types, with their status and an Edit link. Shows every language or only the selected culture.",
    Category = "Dashboard",
    ConfigurationType = typeof(DashboardRecentChangesConfiguration),
    IconClass = "fa-history",
    Order = 2
)]
public class DashboardRecentChangesViewComponent : DashboardWidgetViewComponent
{
    protected override async Task<object> LoadAsync(IDashboardModel dashboard, object? config, CancellationToken ct)
        // The default (no configuration stored) covers only the selected culture.
        => await dashboard.GetRecentChangesAsync((config as DashboardRecentChangesConfiguration)?.IncludeEveryLanguage == true, ct);
}
