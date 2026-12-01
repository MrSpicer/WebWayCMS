namespace WebWayCMS.Forms;

/// <summary>One of the items an inherit option currently resolves to (for picking a specific one), with its title.</summary>
public sealed record WidgetInheritItem(Guid NodeId, string Title);
