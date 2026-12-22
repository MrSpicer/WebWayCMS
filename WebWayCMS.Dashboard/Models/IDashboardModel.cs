namespace WebWayCMS.Models.Dashboard;

/// <summary>
/// Builds the /wadmin Dashboard widgets' data from the content type registry and the other registries, one method
/// per widget. Scoped: the described content types (registrations + counts) are read once per request and shared.
/// </summary>
public interface IDashboardModel
{
    /// <summary>The Quick Actions widget: Create New and Manage links of the Content-section types.</summary>
    Task<DashboardQuickActions> GetQuickActionsAsync(CancellationToken ct = default);

    /// <summary>
    /// The Recent Changes widget: the latest changes of the Content-section types. With
    /// <paramref name="everyLanguage"/> the list covers every variant's changes (each row named with its
    /// language, its Edit link targeting it); otherwise only the selected culture's.
    /// </summary>
    Task<DashboardRecentChanges> GetRecentChangesAsync(bool everyLanguage = false, CancellationToken ct = default);

    /// <summary>
    /// The Awaiting Review widget: the drafts in review of the Content-section types, in the selected variant, that the user
    /// may approve, the longest waiting first.
    /// </summary>
    Task<IReadOnlyList<DashboardRecentItem>> GetAwaitingReviewAsync(CancellationToken ct = default);

    /// <summary>The Content widget: a card per Content-section type (the navbar's Content dropdown).</summary>
    Task<IReadOnlyList<DashboardContentTypeCard>> GetContentTypesAsync(CancellationToken ct = default);

    /// <summary>The System widget: a card per other registered type, store-only ones included.</summary>
    Task<IReadOnlyList<DashboardContentTypeCard>> GetSystemTypesAsync(CancellationToken ct = default);

    /// <summary>The Site widget: route, user and media summaries.</summary>
    Task<DashboardSiteSummary> GetSiteSummaryAsync(CancellationToken ct = default);
}
