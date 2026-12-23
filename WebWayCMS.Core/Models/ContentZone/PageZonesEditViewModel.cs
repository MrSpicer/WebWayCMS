namespace WebWayCMS.Models.ContentZone;

/// <summary>
/// Render model for the zone editor of a page or a page layout (the zone tree's root): every zone the root owns,
/// stacked in the zone editor, under a toolbar that publishes or discards the root's drafts.
/// </summary>
public sealed class PageZonesEditViewModel
{
    /// <summary>The root's node id (a page or a page layout).</summary>
    public Guid PageNodeId { get; init; }

    public string PageTitle { get; init; } = string.Empty;

    /// <summary>The root's content type key: <c>pages</c> or <c>pagelayouts</c>.</summary>
    public string ContentType { get; init; } = "pages";

    /// <summary>True when the root is a page layout.</summary>
    public bool IsLayout => string.Equals(ContentType, "pagelayouts", StringComparison.OrdinalIgnoreCase);

    /// <summary>The root type's singular name for labels (e.g. "page", "page layout").</summary>
    public string KindLabel => IsLayout ? "page layout" : "page";

    /// <summary>The list the root belongs to (crumb and Back button), e.g. "Pages".</summary>
    public string ListLabel => IsLayout ? "Page Layouts" : "Pages";

    /// <summary>
    /// For a page: the page layout its layout zones belong to (its own choice, else the site default), linked as
    /// "Edit layout"; null when it has none, and always for a layout.
    /// </summary>
    public Guid? LayoutNodeId { get; init; }

    /// <summary>True when the root has a published version (it is live).</summary>
    public bool IsPublished { get; init; }

    /// <summary>True when the root's fields or any of its zone items have unpublished drafts.</summary>
    public bool HasPendingChanges { get; init; }

    /// <summary>True when the pending changes include zone-item drafts (what Discard throws away).</summary>
    public bool HasPendingZoneChanges { get; init; }

    public IReadOnlyList<PageZoneSlot> Slots { get; init; } = [];

    /// <summary>
    /// Zones owned by the root's widgets; the editor lists those it did not render (see
    /// <see cref="ZoneEditRenderLog"/>) in its "Unplaced content" panel.
    /// </summary>
    public IReadOnlyList<UnplacedZoneCandidate> UnplacedCandidates { get; init; } = [];

    /// <summary>The theme the page's (or layout's) widgets render with in this editor.</summary>
    public string? Theme { get; init; }
}
