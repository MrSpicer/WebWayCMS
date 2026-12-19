using WebWayCMS.Data.Services;

namespace WebWayCMS.Models.Dashboard;

/// <summary>
/// The Site summary: active CMS routes, users by account state, and the media library (<see cref="MediaHref"/> is
/// the Images admin list, null when there is none), headed by the current site's name.
/// </summary>
public sealed record DashboardSiteSummary(int ActiveRouteCount, DashboardUserSummary Users, MediaLibrarySummary? Media, string? MediaHref)
{
    /// <summary>The current site's name; null when it is not known (no site service, or no site yet).</summary>
    public string? SiteName { get; init; }
}
