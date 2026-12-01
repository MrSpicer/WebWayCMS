namespace WebWayCMS.ContentZones;

/// <summary>One level of the render tree in a <see cref="WidgetContext"/>: a page, a zone or a zone item.</summary>
public sealed record WidgetContextFrame
{
    public required WidgetContextFrameKind Kind { get; init; }

    /// <summary>The page's, zone's or item's node id.</summary>
    public required Guid NodeId { get; init; }

    /// <summary>The widget component (item frames) or the page controller (the page frame).</summary>
    public string? ComponentName { get; init; }

    /// <summary>The typed configuration the item (or page) renders with.</summary>
    public object? Configuration { get; init; }

    /// <summary>The content this level renders, runtime subjects first, then configured ones in declaration order.</summary>
    public IReadOnlyList<WidgetContextSubject> Subjects { get; init; } = [];

    /// <summary>Zone frames only: the zone's items, by position.</summary>
    public IReadOnlyList<WidgetContextZoneItem> ZoneItems { get; init; } = [];

    /// <summary>Zone frames only: the slot the zone renders in.</summary>
    public string? Slot { get; init; }
}
