using WebWayCMS.Accounts.Permissions;

namespace WebWayCMS.Models.Permissions;

/// <summary>An item's permission grid (the zone editor's Permissions panel), and what a save just did.</summary>
public sealed class ItemPermissionGridViewModel
{
    public required string ContentType { get; init; }
    public required Guid NodeId { get; init; }
    public required ItemPermissionGrid Grid { get; init; }

    /// <summary>How many cells were saved and why others were not; null when the grid was only opened.</summary>
    public PermissionChangeResult? Result { get; init; }
}
