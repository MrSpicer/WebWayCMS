using System.Security.Claims;

using WebWayCMS.Data.Services.Lifecycle;

namespace WebWayCMS.Controllers.Admin.Handlers;

/// <summary>
/// The one rule for a handler's <see cref="IAdminCrudHandler.WriteRoles"/> /
/// <see cref="IAdminCrudHandler.PublishRoles"/>, shared by the admin controllers and the MCP tools.
/// </summary>
public static class RoleAccess
{
    /// <summary>
    /// Whether <paramref name="user"/> holds one of <paramref name="roles"/>; a null list means Admin only.
    /// </summary>
    /// <summary>
    /// The roles <paramref name="action"/> on <paramref name="handler"/>'s type needs; null means Admin only. Applied by a
    /// caller built without the lifecycle gate (unit tests), whose guard decides by the permission rules instead.
    /// </summary>
    public static string[]? RolesFor(IAdminCrudHandler handler, ContentLifecycleAction action)
    {
        ArgumentNullException.ThrowIfNull(handler);
        return action switch
        {
            ContentLifecycleAction.Revert or ContentLifecycleAction.Discard => null,
            ContentLifecycleAction.Publish or ContentLifecycleAction.Unpublish => handler.PublishRoles,
            _ => handler.WriteRoles
        };
    }

    public static bool Allows(string[]? roles, ClaimsPrincipal? user)
    {
        if (user == null) return false;

        return roles == null
            ? user.IsInRole(PreviewConstants.AdminRole)
            : roles.Any(user.IsInRole);
    }
}
