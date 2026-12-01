namespace WebWayCMS.ContentZones;

/// <summary>
/// One item of a zone frame: the static picture of a sibling (its component and stored configuration),
/// never what it resolved while rendering.
/// </summary>
public sealed record WidgetContextZoneItem(Guid NodeId, string ComponentName, int Ordinal, object? Configuration);
