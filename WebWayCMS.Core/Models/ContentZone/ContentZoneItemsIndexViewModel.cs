namespace WebWayCMS.Models.ContentZone;

/// <summary>
/// The zone items admin list: every item's current draft, or one zone's when <see cref="ZoneId"/> is set (the
/// <c>?ContentZoneNodeId=</c> filter).
/// </summary>
public sealed class ContentZoneItemsIndexViewModel
{
    /// <summary>The zone the list is filtered by; <see cref="Guid.Empty"/> for every item.</summary>
    public Guid ZoneId { get; set; }
    public string ZoneName { get; set; } = string.Empty;
    public string ZoneDescription { get; set; } = string.Empty;
    public List<ContentZoneItemRowViewModel> Items { get; set; } = new();
}
