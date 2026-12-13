using WebWayCMS.Models.Shared;

namespace WebWayCMS.Models.Article;

public sealed class ArticleListIndexViewModel
{
    public List<ArticleListItemViewModel> ArticleLists { get; set; } = new();

    /// <summary>Which page of the list this is (the admin list pager).</summary>
    public ListPaging Paging { get; init; } = ListPaging.Empty;
}