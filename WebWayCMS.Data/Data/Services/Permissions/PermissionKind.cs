namespace WebWayCMS.Data.Services.Permissions;

/// <summary>Whether a permission is a content action, which applies to a target, or a named permission, which has none.</summary>
public enum PermissionKind
{
    ContentAction = 0,
    Named = 1
}
