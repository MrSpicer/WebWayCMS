using WebWayCMS.Data.Services.Variants;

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
    /// <see cref="GetCountsByTypeAsync"/> for one variant of the selected culture: <see cref="ContentTypeCounts.Total"/>
    /// counts the items with a version there, and <see cref="ContentTypeCounts.NotTranslated"/> the items that exist
    /// in the default variant but have none there (the Dashboard's "n not translated").
    /// </summary>
    Task<IReadOnlyDictionary<string, ContentTypeCounts>> GetVariantCountsByTypeAsync(
        ContentVariant variant, CancellationToken ct = default);

    /// <summary>
    /// The <paramref name="take"/> most recently saved items of <paramref name="contentTypeKeys"/>, newest first,
    /// one per item.
    /// </summary>
    Task<IReadOnlyList<RecentContentItem>> GetRecentlyChangedAsync(
        IReadOnlyCollection<string> contentTypeKeys, int take, CancellationToken ct = default);

    /// <summary>
    /// <see cref="GetRecentlyChangedAsync"/> restricted to <paramref name="variant"/>'s own versions (the Dashboard's
    /// Recent Changes in a translation cover that language's edits).
    /// </summary>
    Task<IReadOnlyList<RecentContentItem>> GetRecentlyChangedInVariantAsync(
        ContentVariant variant, IReadOnlyCollection<string> contentTypeKeys, int take, CancellationToken ct = default);

    /// <summary>
    /// The items of <paramref name="contentTypeKeys"/> whose current draft in <paramref name="variant"/> is in review, the
    /// longest waiting first (at most <paramref name="take"/>).
    /// </summary>
    Task<IReadOnlyList<RecentContentItem>> GetInReviewAsync(
        ContentVariant variant, IReadOnlyCollection<string> contentTypeKeys, int take, CancellationToken ct = default);
}
