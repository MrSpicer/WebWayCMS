using WebWayCMS.Data.Models;

namespace WebWayCMS.Controllers.Admin.Handlers;

/// <summary>
/// One child of a parent through a containment (its current draft), as the parent's children panel and
/// MCP <c>list_children</c> show it. <see cref="Ordinal"/> is its position when the relation is ordered.
/// <see cref="Culture"/>/<see cref="Segment"/> name the variant the shown draft belongs to, so a list can
/// mark a child that is not translated into the selected variant (it shows the fallback's draft).
/// </summary>
public sealed record RelatedChild(
    Guid Id,
    string Title,
    ContentVersionState State,
    int Ordinal,
    string Culture = "",
    string Segment = "");
