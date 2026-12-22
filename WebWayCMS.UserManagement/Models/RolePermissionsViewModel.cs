using WebWayCMS.Accounts.Permissions;

namespace WebWayCMS.Models.Users;

/// <summary>
/// A role's permission matrix on the roles page: one tab at one scope, the page it came from (<see cref="ListUrl"/>, the roles
/// list) and the Explain box's question and answer (<see cref="ExplainTarget"/> as <see cref="PermissionCellValues.Target"/>).
/// </summary>
public sealed class RolePermissionsViewModel
{
    public required PermissionMatrix Matrix { get; init; }
    public required string ListUrl { get; init; }
    public string CurrentUrl { get; init; } = string.Empty;
    public string? ExplainUser { get; init; }
    public string? ExplainPermission { get; init; }
    public string? ExplainTarget { get; init; }
    public PermissionExplanation? Explanation { get; init; }
}
