using WebWayCMS.Models.Editing;

namespace WebWayCMS.Admin.Partials;

/// <summary>
/// An editor screen's concurrent editing awareness, put in ViewData by the action that renders the screen;
/// <c>_LayoutAdmin</c> renders the banner region whose data attributes <c>editing-awareness.js</c> reads.
/// </summary>
/// <param name="Screen">What the screen reports with its heartbeats.</param>
/// <param name="HeartbeatSeconds">Seconds between heartbeats.</param>
public sealed record EditingAwarenessViewModel(EditingScreen Screen, int HeartbeatSeconds)
{
    /// <summary>The ViewData key.</summary>
    public const string ViewDataKey = "Admin:EditingAwareness";

    /// <summary>
    /// The form field <c>admin.js</c> adds to a native form post with the screen's cursor, so an edit form that
    /// re-renders after a failed save keeps reporting the changes since it was first loaded.
    /// </summary>
    public const string CursorFieldName = "__wwEditingCursor";
}
