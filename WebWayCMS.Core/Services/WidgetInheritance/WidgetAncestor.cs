using WebWayCMS.ContentZones;

namespace WebWayCMS.Services.WidgetInheritance;

/// <summary>
/// A saved ancestor of a zone item (or of a zone): a container item, or the page at the root.
/// </summary>
/// <param name="Kind"><see cref="WidgetContextFrameKind.Item"/> or <see cref="WidgetContextFrameKind.Page"/>.</param>
/// <param name="NodeId">The item's or page's node id.</param>
/// <param name="ComponentName">The item's widget, or the page's controller.</param>
/// <param name="ConfigurationType">The configuration type it renders with, when it resolves.</param>
public sealed record WidgetAncestor(WidgetContextFrameKind Kind, Guid NodeId, string ComponentName, Type? ConfigurationType)
{
    /// <summary>
    /// What its saved (current draft) configuration renders, in declaration order (a page first lists itself): the
    /// same configured subjects its render-time frame carries.
    /// </summary>
    public IReadOnlyList<WidgetContextSubject> Subjects { get; init; } = [];
}
