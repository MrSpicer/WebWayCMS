using WebWayCMS.Data.Models;

namespace WebWayCMS.Services.Permissions;

/// <summary>
/// Reads the component of one content type's items (<see cref="ContentComponent"/>), so the permission rules can name it: a
/// widget or page type is a target (use is <c>content.create</c>, configure <c>content.edit</c>, view <c>content.view</c>), and
/// each of its settings a field keyed <c>{component}/{setting}</c>. One per content type whose items have a component.
/// </summary>
public interface IContentComponentDescriber
{
    /// <summary>The content type whose items it reads (e.g. <c>contentzoneitems</c>).</summary>
    string ContentType { get; }

    /// <summary>What its components are: <see cref="PermissionTargetKind.Widget"/> or <see cref="PermissionTargetKind.PageType"/>.</summary>
    PermissionTargetKind Kind { get; }

    /// <summary>The component of the item's current draft; null for an unknown item.</summary>
    Task<string?> CurrentKeyAsync(Guid nodeId, CancellationToken ct = default);

    /// <summary>The component and settings of a stored row or of a form of this type; null for any other object.</summary>
    Task<ContentComponent?> DescribeAsync(object rowOrForm, CancellationToken ct = default);

    /// <summary>Puts <paramref name="settingsJson"/> into a form of this type; false for any other object.</summary>
    bool TrySetSettings(object form, string settingsJson);

    /// <summary>The settings' type of <paramref name="componentKey"/> (its configuration type); null when it has none.</summary>
    Task<Type?> SettingsTypeAsync(string componentKey, CancellationToken ct = default);
}
