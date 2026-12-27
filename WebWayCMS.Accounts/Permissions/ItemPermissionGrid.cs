namespace WebWayCMS.Accounts.Permissions;

/// <summary>
/// The rules of one item as a grid of roles and permissions. A cell is the role's unconditional rule of the current site that
/// covers the item and everything inside it.
/// </summary>
/// <param name="OtherRules">
/// How many of the item's rules no cell shows: one with conditions, another coverage or scope, or a permission or role the grid lacks.
/// </param>
public sealed record ItemPermissionGrid(
    IReadOnlyList<ItemPermissionColumn> Columns, IReadOnlyList<ItemPermissionRow> Rows, int OtherRules);
