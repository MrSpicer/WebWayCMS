using WebWayCMS.Data.Services;

namespace WebWayCMS.Models.Dashboard;

/// <summary>
/// The Site summary: active CMS routes, users by account state, and the media library (<see cref="MediaHref"/> is
/// the Images admin list, null when there is none).
/// </summary>
public sealed record DashboardSiteSummary(int ActiveRouteCount, DashboardUserSummary Users, MediaLibrarySummary Media, string? MediaHref);
