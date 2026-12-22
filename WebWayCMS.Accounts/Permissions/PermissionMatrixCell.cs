using WebWayCMS.Data.Models;

namespace WebWayCMS.Accounts.Permissions;

/// <summary>
/// One cell: the role's rule for <see cref="Permission"/> on the row's target at the chosen scope (null = inherit), and
/// whether the role would be allowed without that rule (<see cref="InheritedAllowed"/>: wider scopes and wider targets).
/// </summary>
public sealed record PermissionMatrixCell(string Permission, PermissionEffect? Effect, bool InheritedAllowed);
