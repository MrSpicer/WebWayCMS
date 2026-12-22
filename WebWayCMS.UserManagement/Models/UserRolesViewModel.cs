using WebWayCMS.Data.Services.Users;

namespace WebWayCMS.Models.Users;

/// <summary>The User Roles widget.</summary>
public sealed class UserRolesViewModel
{
    public IReadOnlyList<RoleSummary> Roles { get; init; } = [];

    public string CurrentUrl { get; init; } = string.Empty;

    /// <summary>A role's permission matrix, when the page asks for one (<c>?role=</c>); the roles list is not shown then.</summary>
    public RolePermissionsViewModel? Permissions { get; init; }

    /// <summary>The roles page itself, without its query: the base of the matrix links.</summary>
    public string ListUrl { get; init; } = string.Empty;
}
