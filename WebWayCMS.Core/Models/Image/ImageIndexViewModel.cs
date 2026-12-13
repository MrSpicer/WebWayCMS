using WebWayCMS.Models.Shared;

namespace WebWayCMS.Models.Image;

public sealed class ImageIndexViewModel
{
    public List<ImageItemViewModel> Images { get; init; } = new();

    /// <summary>Which page of the list this is (the admin list pager).</summary>
    public ListPaging Paging { get; init; } = ListPaging.Empty;
}
