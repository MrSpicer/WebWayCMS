namespace WebWayCMS.Data.Services.Permissions;

/// <summary>
/// One permission the catalogue offers. The kernel declares the content actions (<see cref="ContentPermissions"/>);
/// modules and the host declare named ones. <see cref="Key"/> is stored in rules: never change it.
/// </summary>
public sealed record PermissionDefinition
{
    public const int MaxKeyLength = 128;

    public PermissionDefinition(string key, string displayName, PermissionKind kind, string module)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        ArgumentException.ThrowIfNullOrWhiteSpace(displayName);
        ArgumentException.ThrowIfNullOrWhiteSpace(module);
        if (key.Length > MaxKeyLength || key == ContentPermissions.All || key.Any(char.IsWhiteSpace))
            throw new ArgumentException($"'{key}' is not a valid permission key.", nameof(key));
        Key = key;
        DisplayName = displayName;
        Kind = kind;
        Module = module;
    }

    public string Key { get; }

    /// <summary>The English name; the admin translates it where it is shown.</summary>
    public string DisplayName { get; }

    public PermissionKind Kind { get; }

    /// <summary>The module or host that declares it.</summary>
    public string Module { get; }
}
