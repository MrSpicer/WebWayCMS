namespace WebWayCMS.Models.ContentZone;

/// <summary>What owns the zone a zone item sits in, for the admin list's Owner column.</summary>
public enum ZoneItemOwnerKind
{
    /// <summary>The zone has no owner (a global zone of an older release) or its owner node is gone.</summary>
    None,
    Page,
    PageLayout,
    /// <summary>A container widget (e.g. a Layout) whose nested zone holds the item.</summary>
    Item,
}
