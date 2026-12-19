using WebWayCMS.Data.Models;

namespace WebWayCMS.Models.ContentZone;

/// <summary>Zone item writes the zone editor makes outside an admin form.</summary>
public interface IContentZoneModel
{
    /// <summary>
    /// Saves a zone item (see <c>IContentZoneService.UpdateItemAsync</c>). When the save changes a container's
    /// view, its nested content moves into the new view's zones in the same write.
    /// </summary>
    Task<bool> UpdateItemAsync(ContentZoneItemDTO item, CancellationToken ct = default, int? expectedVersionNumber = null);
}
