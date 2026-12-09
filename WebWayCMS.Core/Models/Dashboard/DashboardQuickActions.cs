namespace WebWayCMS.Models.Dashboard;

/// <summary>The Quick Actions card: a Create New link and a Manage link per Content-section type.</summary>
public sealed record DashboardQuickActions(IReadOnlyList<DashboardLink> CreateLinks, IReadOnlyList<DashboardLink> ManageLinks);
