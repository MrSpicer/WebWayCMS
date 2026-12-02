namespace WebWayCMS.Data.Services.ContentTypes;

/// <summary>
/// Content-type-generic statistics over every content node (CMS and host types alike), for overviews such as the
/// admin Dashboard. Reads current drafts and published versions directly, never through a read context.
/// </summary>
public interface IContentOverviewService
{
    /// <summary>The counts of every content type key that has at least one item (case-insensitive keys).</summary>
    Task<IReadOnlyDictionary<string, ContentTypeCounts>> GetCountsByTypeAsync(CancellationToken ct = default);

    /// <summary>
    /// The <paramref name="take"/> most recently saved items of <paramref name="contentTypeKeys"/>, newest first,
    /// one per item.
    /// </summary>
    Task<IReadOnlyList<RecentContentItem>> GetRecentlyChangedAsync(
        IReadOnlyCollection<string> contentTypeKeys, int take, CancellationToken ct = default);
}
