using WebWayCMS.Models.Shared;

namespace WebWayCMS.Models.ContentBlock;

public sealed class ContentBlockIndexViewModel
{
    public List<ContentBlockItemViewModel> ContentBlocks { get; init; } = new();

    /// <summary>Which page of the list this is (the admin list pager).</summary>
    public ListPaging Paging { get; init; } = ListPaging.Empty;
}