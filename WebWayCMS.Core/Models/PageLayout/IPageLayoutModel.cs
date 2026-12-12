using WebWayCMS.Data.Services;

namespace WebWayCMS.Models.PageLayout;

/// <summary>The page layout content type's operations beyond the generic admin handler.</summary>
public interface IPageLayoutModel
{
    /// <summary>
    /// Publishes the layout and, in the same change set, every pending item in its zones, then records a Published
    /// page-history entry. A zone failure after the layout went live is reported, those items stay pending.
    /// </summary>
    Task<(bool Success, string? ErrorMessage)> PublishLayoutAsync(Guid nodeId, CancellationToken ct = default);

    /// <summary>
    /// Publishes only the listed pending zone items of a published layout, leaving the layout and its other drafts
    /// untouched (the content seeder's path).
    /// </summary>
    Task<PageZonePublishResult> PublishZoneItemsAsync(Guid layoutNodeId, IReadOnlyCollection<Guid> itemNodeIds, CancellationToken ct = default);
}
