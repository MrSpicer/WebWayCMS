namespace WebWayCMS.Models.Article;

public sealed class ArticleItemViewModel
{
    public Guid NodeId { get; init; }
    public string Title { get; init; } = string.Empty;
    public string Slug { get; init; } = string.Empty;
    public string AuthorName { get; init; } = string.Empty;
    public bool IsPublished { get; init; }
    public Guid ArticleListId { get; init; }
    public string ArticleListTitle { get; set; } = string.Empty;
    public DateTime CreationDate { get; init; }
    public DateTime ModificationDate { get; init; }
    /// <summary>
    /// The culture of the draft the row shows: the selected one, or the fallback's when the article is not
    /// translated into it (the admin list dims such a row and offers Translate).
    /// </summary>
    public string SourceCulture { get; set; } = string.Empty;
    /// <summary>See <see cref="SourceCulture"/>: the segment of the draft the row shows.</summary>
    public string SourceSegment { get; set; } = string.Empty;
}
