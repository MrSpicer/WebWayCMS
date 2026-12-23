using WebWayCMS.Data.Models;

namespace WebWayCMS.Data.Services.Permissions;

/// <summary>The kernel's named permissions and the rules every installation starts with.</summary>
public static class KernelPermissions
{
    /// <summary>Change the settings of a site or tenant.</summary>
    public const string ManageSettings = "settings.manage";

    /// <summary>Open the admin at <c>/wadmin</c> and its APIs. What can be done there is decided by the other permissions.</summary>
    public const string UseAdmin = "admin.use";

    /// <summary>Empty the recycle bin: delete every entry of the site for good, whatever the Purge rules say.</summary>
    public const string EmptyRecycleBin = "recyclebin.empty";

    /// <summary>
    /// The registries of what code provides (content types, widgets, page types, form components) and the CMS routes: an
    /// Admin's, which Editors are denied by default.
    /// </summary>
    public static IReadOnlyList<string> RegistryContentTypes { get; } = ["contenttypes", "widgets", "pagetypes", "formcomponents", "cmsroutes"];

    public static IReadOnlyList<PermissionDefinition> Definitions { get; } =
    [
        new(ManageSettings, "Manage settings", PermissionKind.Named, "Kernel"),
        new(UseAdmin, "Use the admin", PermissionKind.Named, "Kernel"),
        new(EmptyRecycleBin, "Empty the recycle bin", PermissionKind.Named, "Kernel"),
    ];

    /// <summary>
    /// Admins start with everything, and Editors may use the admin, create, edit and publish every content type, and restore
    /// it from the recycle bin, but not the registries (<see cref="RegistryContentTypes"/>); neither is stored for a system Admin, who is never checked.
    /// </summary>
    public static IReadOnlyList<PermissionDefaultRule> DefaultRules { get; } =
    [
        new(UserProfileRules.AdminRole, ContentPermissions.All),
        .. new[]
        {
            ContentPermissions.View, ContentPermissions.Create, ContentPermissions.Edit, ContentPermissions.Publish,
            ContentPermissions.Unpublish, ContentPermissions.Restore, ContentPermissions.Move, ContentPermissions.Submit,
            ContentPermissions.RestoreDeleted,
        }.Select(p => new PermissionDefaultRule(UserProfileRules.EditorRole, p)),
        new(UserProfileRules.EditorRole, UseAdmin),
        .. RegistryContentTypes.Select(type => new PermissionDefaultRule(
            UserProfileRules.EditorRole, ContentPermissions.All, PermissionEffect.Deny, PermissionTargetKind.ContentType, type)),
    ];
}
