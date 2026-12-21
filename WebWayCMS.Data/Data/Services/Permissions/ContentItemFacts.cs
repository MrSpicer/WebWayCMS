using WebWayCMS.Data.Models;

namespace WebWayCMS.Data.Services.Permissions;

/// <summary>What a permission check needs to know about an existing item.</summary>
/// <param name="CreatedBy">The id of the user who created it; null when the system did.</param>
/// <param name="State">The state of its current draft in the variant asked about.</param>
/// <param name="Ancestors">Its containment parents, nearest first (a zone item's zone, then the zone's owner, …).</param>
public sealed record ContentItemFacts(string? CreatedBy, ContentVersionState? State, IReadOnlyList<Guid> Ancestors)
{
    /// <summary>An item that does not exist (yet).</summary>
    public static ContentItemFacts None { get; } = new(null, null, []);
}
