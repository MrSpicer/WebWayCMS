using WebWayCMS.Data.Models;
using WebWayCMS.Models.Shared;

namespace WebWayCMS.Models.ContentZone;

public class ContentZoneIndexViewModel
{
    public List<ContentZoneDTO> Zones { get; set; } = [];

    /// <summary>Which page of the list this is (the admin list pager).</summary>
    public ListPaging Paging { get; init; } = ListPaging.Empty;
    public Guid? FilterPageId { get; set; }
    public string? FilterPageRoute { get; set; }
    public Guid? FilterParentZoneId { get; set; }
    public string? FilterParentZoneName { get; set; }
    public HashSet<Guid> ZoneIdsWithChildren { get; set; } = [];
    public Dictionary<Guid, int> AssignmentCountsByNodeId { get; set; } = [];
}
