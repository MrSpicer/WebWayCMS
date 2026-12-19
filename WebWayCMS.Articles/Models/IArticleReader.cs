namespace WebWayCMS.Models.Article;

/// <summary>
/// Public (read-context aware) article reads, used by the Article widget. An article is only visible
/// while its article list is visible in the same read context.
/// </summary>
public interface IArticleReader
{
    /// <summary>The article with this node id, or null when it (or its list) is not visible.</summary>
    Task<ArticleViewModel?> GetViewModelAsync(Guid nodeId, CancellationToken ct = default);

    /// <summary>The article with this slug, or null when it (or its list) is not visible.</summary>
    Task<ArticleViewModel?> GetBySlugAsync(string slug, CancellationToken ct = default);

    /// <summary>
    /// The slug of the article's published version per variant culture (<c>""</c> = the site's default culture;
    /// default segment only), for the page head's <c>hreflang</c> links on the article's own URL. Empty when nothing
    /// is published.
    /// </summary>
    Task<IReadOnlyDictionary<string, string>> GetPublishedSlugsAsync(Guid nodeId, CancellationToken ct = default);

    /// <summary>
    /// The visible articles of a list, sorted by <paramref name="sortOrder"/> (<see cref="ArticleSortOrder"/>)
    /// and capped at <paramref name="maxItems"/> when positive; null when the list is not visible.
    /// </summary>
    Task<ArticleListViewModel?> GetListAsync(Guid articleListNodeId, int? maxItems, string? sortOrder, CancellationToken ct = default);
}
