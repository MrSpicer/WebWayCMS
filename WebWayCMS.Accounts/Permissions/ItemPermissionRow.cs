namespace WebWayCMS.Accounts.Permissions;

/// <summary>A role (or a reserved holder) of an item's permission grid, with a cell for each column.</summary>
public sealed record ItemPermissionRow(string RoleName, IReadOnlyList<PermissionMatrixCell> Cells);
