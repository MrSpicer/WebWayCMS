using WebWayCMS.Models.Shared;

namespace WebWayCMS.Models.Page;

public sealed class PageIndexViewModel
{
    public List<PageTreeNode> Pages { get; init; } = new();

    /// <summary>Which page of the list this is (the admin list pager).</summary>
    public ListPaging Paging { get; init; } = ListPaging.Empty;
}