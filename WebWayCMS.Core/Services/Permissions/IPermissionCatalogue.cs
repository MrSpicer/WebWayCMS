using WebWayCMS.Data.Services.Permissions;

namespace WebWayCMS.Services.Permissions;

/// <summary>
/// Every permission and default rule the kernel, the installed modules and the host declare, and the targets a rule
/// can name, taken from the content type, widget and page type registries.
/// </summary>
public interface IPermissionCatalogue
{
    /// <summary>The content actions first, then the named permissions in declaration order.</summary>
    IReadOnlyList<PermissionDefinition> Permissions { get; }

    /// <summary>The rules a new installation starts with.</summary>
    IReadOnlyList<PermissionDefaultRule> DefaultRules { get; }

    /// <summary>The permission with <paramref name="key"/> (case-insensitive), or null.</summary>
    PermissionDefinition? Find(string? key);

    /// <summary>
    /// Everything, then each content type followed by its fields, then the widgets and the page types of the current
    /// site, each followed by its settings (fields keyed <c>{widget}/{setting}</c>). Items are not listed: an item rule names
    /// any node.
    /// </summary>
    Task<IReadOnlyList<PermissionTarget>> GetTargetsAsync(CancellationToken ct = default);
}
