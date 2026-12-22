using WebWayCMS.Data.Models;

namespace WebWayCMS.Services.Permissions;

/// <summary>
/// Something a rule can name as its target: everything, a content type, one of its fields, a widget or a page type.
/// <see cref="ContentType"/> is what a field belongs to: a content type, or the widget or page type of a setting.
/// </summary>
public sealed record PermissionTarget(PermissionTargetKind Kind, string? Key, string DisplayName, string? ContentType = null);
