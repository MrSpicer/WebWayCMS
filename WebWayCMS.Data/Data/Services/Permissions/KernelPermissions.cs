using WebWayCMS.Data.Models;

namespace WebWayCMS.Data.Services.Permissions;

/// <summary>The kernel's named permissions and the rules every installation starts with.</summary>
public static class KernelPermissions
{
    /// <summary>Change the settings of a site or tenant.</summary>
    public const string ManageSettings = "settings.manage";

    public static IReadOnlyList<PermissionDefinition> Definitions { get; } =
    [
        new(ManageSettings, "Manage settings", PermissionKind.Named, "Kernel"),
    ];

    /// <summary>
    /// Admins start with everything, and Editors may create, edit and publish every content type; neither is stored
    /// for a system Admin, who is never checked.
    /// </summary>
    public static IReadOnlyList<PermissionDefaultRule> DefaultRules { get; } =
    [
        new(UserProfileRules.AdminRole, ContentPermissions.All),
        .. new[]
        {
            ContentPermissions.View, ContentPermissions.Create, ContentPermissions.Edit, ContentPermissions.Publish,
            ContentPermissions.Unpublish, ContentPermissions.Restore, ContentPermissions.Move, ContentPermissions.Submit,
        }.Select(p => new PermissionDefaultRule(UserProfileRules.EditorRole, p)),
    ];
}
