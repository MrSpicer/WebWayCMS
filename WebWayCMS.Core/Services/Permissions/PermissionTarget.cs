using WebWayCMS.Data.Models;

namespace WebWayCMS.Services.Permissions;

/// <summary>
/// Something a rule can name as its target: everything, a content type, one of its fields, a widget or a page type.
/// <see cref="ContentType"/> is the type a field belongs to.
/// </summary>
public sealed record PermissionTarget(PermissionTargetKind Kind, string? Key, string DisplayName, string? ContentType = null);
