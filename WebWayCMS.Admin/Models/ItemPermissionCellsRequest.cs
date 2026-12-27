namespace WebWayCMS.Models.Permissions;

/// <summary>The changed cells of an item's permission grid.</summary>
public sealed class ItemPermissionCellsRequest
{
    public List<ItemPermissionCellInput>? Cells { get; set; }
}
