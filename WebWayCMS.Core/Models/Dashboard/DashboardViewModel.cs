using WebWayCMS.Data.Services;

namespace WebWayCMS.Models.Dashboard;

/// <summary>
/// The /wadmin Dashboard: a card per content type (Content section, then System), the site summary
/// (routes, users, media), recent changes and quick actions, all from the registries.
/// </summary>
public sealed record DashboardViewModel(
    IReadOnlyList<DashboardContentTypeCard> ContentTypes,
    IReadOnlyList<DashboardContentTypeCard> SystemTypes,
    IReadOnlyList<DashboardRecentItem> Recent,
    IReadOnlyList<DashboardLink> CreateLinks,
    IReadOnlyList<DashboardLink> ManageLinks,
    int ActiveRouteCount,
    DashboardUserSummary Users,
    MediaLibrarySummary Media,
    string? MediaHref);
