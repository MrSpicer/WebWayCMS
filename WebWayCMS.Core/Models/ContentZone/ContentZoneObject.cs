using WebWayCMS.ContentZones;

namespace WebWayCMS.Models.ContentZone;

//probably move this to Data and use as dto
public class ContentZoneObject : IContentZoneObject
{
    /// <summary>
    /// The content node ID of this content zone item.
    /// </summary>
    public Guid Id { get; set; } = Guid.Empty;

    public int Ordinal { get; set; } = 0;
    public Guid ZoneId { get; set; }

    /// <summary>
    /// The version number of the row this object was mapped from, rendered as a data attribute so
    /// the zone editor's saves can carry it as the expected version (concurrency check).
    /// </summary>
    public int VersionNumber { get; set; }

    /// <summary>The variant the item was read in; empty for the default one.</summary>
    public string Culture { get; set; } = string.Empty;

    /// <inheritdoc cref="Culture"/>
    public string Segment { get; set; } = string.Empty;

    public string ComponentName { get; set; } = string.Empty;

    /// <summary>
    /// False when this host has no view component with the name: the module that brought it was removed, or is for
    /// another kind of host. The item is left out of a page, and the zone editor says so in its place.
    /// </summary>
    public bool IsInstalled { get; set; } = true;
    public object ComponentProperties { get; set; } = default!;

    /// <summary>
    /// The item's widget metadata (display mode + admin presentation fields), deserialized
    /// from the zone item's <c>MetadataJson</c> column at map time.
    /// </summary>
    public WidgetMetadata Metadata { get; set; } = new();
}
