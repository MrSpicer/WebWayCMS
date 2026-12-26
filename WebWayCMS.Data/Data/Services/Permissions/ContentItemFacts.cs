using WebWayCMS.Data.Models;

namespace WebWayCMS.Data.Services.Permissions;

/// <summary>What a permission check needs to know about an existing item.</summary>
/// <param name="CreatedBy">The id of the user who created it; null when the system did.</param>
/// <param name="State">The state of its current draft in the variant asked about.</param>
/// <param name="Ancestors">Its containment parents, nearest first (a zone item's zone, then the zone's owner, …).</param>
/// <param name="Author">The id of the user who made its current draft (whose change an approval approves); null for the system.</param>
/// <param name="ComponentKind">Whether that draft's component is a widget or a page type; null for a type without components.</param>
/// <param name="ComponentKey">That draft's widget or page type.</param>
public sealed record ContentItemFacts(
    string? CreatedBy, ContentVersionState? State, IReadOnlyList<Guid> Ancestors, string? Author = null,
    PermissionTargetKind? ComponentKind = null, string? ComponentKey = null)
{
    /// <summary>An item that does not exist (yet).</summary>
    public static ContentItemFacts None { get; } = new(null, null, []);
}
