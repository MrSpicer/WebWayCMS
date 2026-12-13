using WebWayCMS.Models.Shared;

namespace WebWayCMS.Models.PageLayout;

/// <summary>The Page Layouts admin list.</summary>
public sealed class PageLayoutIndexViewModel
{
    public List<PageLayoutItemViewModel> PageLayouts { get; init; } = [];

    /// <summary>Which page of the list this is (the admin list pager).</summary>
    public ListPaging Paging { get; init; } = ListPaging.Empty;
}
