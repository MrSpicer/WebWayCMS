namespace WebWayCMS.Models.Dashboard;

/// <summary>Builds the /wadmin Dashboard from the content type registry and the other registries.</summary>
public interface IDashboardModel
{
    Task<DashboardViewModel> GetAsync(CancellationToken ct = default);
}
