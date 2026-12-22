using WebWayCMS.Data.Models;

namespace WebWayCMS.Accounts.Permissions;

/// <summary>
/// A row of the matrix: a target (<see cref="Kind"/> and <see cref="Key"/>; a named permission's row targets everything),
/// its English name, the group it is listed under (a field's content type or component, a named permission's module) and
/// its cells.
/// </summary>
public sealed record PermissionMatrixRow(
    PermissionTargetKind Kind, string? Key, string DisplayName, string? Group, IReadOnlyList<PermissionMatrixCell> Cells);
