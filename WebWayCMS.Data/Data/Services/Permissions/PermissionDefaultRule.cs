using WebWayCMS.Data.Models;

namespace WebWayCMS.Data.Services.Permissions;

/// <summary>
/// A rule a module or the host starts installations with: a system-wide rule for a role on a target. It is applied
/// once, never over a change an admin made.
/// </summary>
public sealed record PermissionDefaultRule(
    string RoleName,
    string Permission,
    PermissionEffect Effect = PermissionEffect.Allow,
    PermissionTargetKind TargetKind = PermissionTargetKind.Everything,
    string? TargetKey = null)
{
    /// <summary>What identifies the rule in the ledger of stored defaults: every field, without case.</summary>
    public string Key => $"{RoleName.Trim()}|{Permission}|{Effect}|{TargetKind}|{TargetKey}".ToLowerInvariant();
}
