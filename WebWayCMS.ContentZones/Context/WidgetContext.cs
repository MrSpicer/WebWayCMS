namespace WebWayCMS.ContentZones;

/// <summary>
/// What a widget's ancestors render: an immutable chain of frames, outermost first (page → zone → item →
/// zone → item …). It travels down the render tree in ViewData (<see cref="ViewDataKey"/>), each zone and
/// widget pushing its own frame onto a copy, so a nested widget sees exactly its own ancestors. A widget
/// configuration's "inherit from parent" bindings are resolved against it.
/// </summary>
public sealed class WidgetContext
{
    /// <summary>The ViewData key that carries the context down the render tree.</summary>
    public const string ViewDataKey = "ContentZone:WidgetContext";

    /// <summary>No ancestors (a top-level render outside any page).</summary>
    public static readonly WidgetContext Empty = new([]);

    private readonly WidgetContextFrame[] _frames;

    private WidgetContext(WidgetContextFrame[] frames)
    {
        _frames = frames;
    }

    /// <summary>Every frame, outermost first.</summary>
    public IReadOnlyList<WidgetContextFrame> Frames => _frames;

    /// <summary>The item frames, innermost (nearest) first.</summary>
    public IEnumerable<WidgetContextFrame> Items
        => _frames.Reverse().Where(f => f.Kind == WidgetContextFrameKind.Item);

    /// <summary>A new context with <paramref name="frame"/> added innermost; this one is unchanged.</summary>
    public WidgetContext Push(WidgetContextFrame frame)
    {
        ArgumentNullException.ThrowIfNull(frame);
        return new WidgetContext([.. _frames, frame]);
    }

    /// <summary>Whether <paramref name="itemNodeId"/> is one of the zone items enclosing the current render.</summary>
    public bool IsAncestorItem(Guid itemNodeId)
        => _frames.Any(f => f.Kind == WidgetContextFrameKind.Item && f.NodeId == itemNodeId);
}
