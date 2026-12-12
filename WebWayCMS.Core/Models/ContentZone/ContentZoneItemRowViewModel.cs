namespace WebWayCMS.Models.ContentZone;

/// <summary>
/// One row of the zone items admin list: an item's current draft with where it sits (zone, slot and the zone's
/// owner) and its publish state. <see cref="Id"/> is the item's node id.
/// </summary>
public sealed class ContentZoneItemRowViewModel
{
    public Guid Id { get; init; }

    /// <summary>The widget's admin label, else its component name.</summary>
    public string Label { get; init; } = string.Empty;
    public string ComponentName { get; init; } = string.Empty;

    public Guid ZoneId { get; init; }
    public string ZoneName { get; init; } = string.Empty;
    public string SlotName { get; init; } = string.Empty;

    public ZoneItemOwnerKind OwnerKind { get; init; }
    public Guid? OwnerNodeId { get; init; }
    public string OwnerTitle { get; init; } = string.Empty;

    public int Ordinal { get; init; }

    /// <summary>False for a removed item (an inactive version), which stays listed so it can be restored.</summary>
    public bool IsActive { get; init; }
    public bool IsPublished { get; init; }
    public bool HasPendingChanges { get; init; }
    public DateTime ModifiedUtc { get; init; }
    public int VersionNumber { get; init; }
}
