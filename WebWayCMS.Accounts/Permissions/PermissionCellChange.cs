using WebWayCMS.Data.Models;

namespace WebWayCMS.Accounts.Permissions;

/// <summary>A cell set to Allow, Deny or (null) Inherit: the permission and the target it is for.</summary>
public sealed record PermissionCellChange(string Permission, PermissionTargetKind Kind, string? Key, PermissionEffect? Effect);
