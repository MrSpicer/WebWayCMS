using WebWayCMS.Attributes;
using WebWayCMS.Models.Dashboard;

namespace WebWayCMS.ViewComponents;

/// <summary>The drafts in review that the user may approve, with an Edit link (the /wadmin Dashboard's Awaiting Review section).</summary>
[ContentZoneComponent(
    DisplayName = "Awaiting Review",
    Description = "The drafts sent for approval that you may approve, the longest waiting first, with an Edit link.",
    Category = "Dashboard",
    IconClass = "fa-clipboard-check",
    Order = 6
)]
public class DashboardAwaitingReviewViewComponent : DashboardWidgetViewComponent
{
    protected override async Task<object> LoadAsync(IDashboardModel dashboard, object? config, CancellationToken ct)
        => await dashboard.GetAwaitingReviewAsync(ct);
}
