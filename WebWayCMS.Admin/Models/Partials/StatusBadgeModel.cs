namespace WebWayCMS.Admin.Partials;

/// <summary>
/// The publish-status badge of an admin list row (<c>_StatusBadge</c>): Draft / Live / Live · Changes pending, plus the
/// item's pending schedule (read once per request through <c>IContentScheduleLookup</c>).
/// </summary>
public sealed record StatusBadgeModel(bool IsPublished, bool HasPendingChanges, Guid NodeId);
