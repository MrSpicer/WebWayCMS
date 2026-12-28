using WebWayCMS.Data.Models;

namespace WebWayCMS.Accounts.Permissions;

/// <summary>A cell of an item's permission grid set to Allow, Deny or (null) Inherit.</summary>
public sealed record ItemPermissionCellChange(string RoleName, string Permission, PermissionEffect? Effect);
