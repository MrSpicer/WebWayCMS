using WebWayCMS.Data.Models;
using WebWayCMS.Models.Shared;

namespace WebWayCMS.Models.Route;

/// <summary>The Routes admin list: one page of the route items' current drafts.</summary>
public sealed class RouteIndexViewModel
{
    public List<RouteDTO> Routes { get; init; } = [];

    /// <summary>Which page of the list this is (the admin list pager).</summary>
    public ListPaging Paging { get; init; } = ListPaging.Empty;
}
