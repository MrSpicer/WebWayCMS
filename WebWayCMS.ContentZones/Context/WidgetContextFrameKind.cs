namespace WebWayCMS.ContentZones;

/// <summary>What a <see cref="WidgetContextFrame"/> stands for in the render tree.</summary>
public enum WidgetContextFrameKind
{
    /// <summary>The page being rendered: the root of the chain.</summary>
    Page,

    /// <summary>A content zone, listing its items (the rendering item's siblings).</summary>
    Zone,

    /// <summary>A zone item (widget) whose view renders the nested content.</summary>
    Item
}
