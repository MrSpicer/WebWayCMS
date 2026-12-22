using System.Globalization;

using WebWayCMS.Accounts.Permissions;
using WebWayCMS.Data.Models;

namespace WebWayCMS.Models.Users;

/// <summary>
/// How the role matrix form names a cell and a target: <c>{permission}|{kind}|{key}|{effect}</c> for a cell's choice
/// (effect <c>allow</c>, <c>deny</c> or empty for inherit) and <c>{kind}|{key}</c> for a target, the kind as its number.
/// </summary>
public static class PermissionCellValues
{
    private const char Separator = '|';

    public static string Target(PermissionTargetKind kind, string? key)
        => $"{((int)kind).ToString(CultureInfo.InvariantCulture)}{Separator}{key}";

    public static string Cell(string permission, PermissionTargetKind kind, string? key, PermissionEffect? effect)
        => $"{permission}{Separator}{Target(kind, key)}{Separator}{effect switch
        {
            PermissionEffect.Allow => "allow",
            PermissionEffect.Deny => "deny",
            _ => string.Empty,
        }}";

    /// <summary>Reads a target; false when <paramref name="value"/> is not one.</summary>
    public static bool TryParseTarget(string? value, out PermissionTargetKind kind, out string? key)
    {
        (kind, key) = (default, null);
        var parts = value?.Split(Separator);
        if (parts is not { Length: 2 } || !int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var number)
            || !Enum.IsDefined((PermissionTargetKind)number))
            return false;
        (kind, key) = ((PermissionTargetKind)number, parts[1].Length == 0 ? null : parts[1]);
        return true;
    }

    /// <summary>Reads a cell's choice; null when <paramref name="value"/> is not one.</summary>
    public static PermissionCellChange? TryParseCell(string? value)
    {
        var parts = value?.Split(Separator);
        if (parts is not { Length: 4 } || parts[0].Length == 0 || !TryParseTarget($"{parts[1]}{Separator}{parts[2]}", out var kind, out var key))
            return null;
        if (parts[3] is not ("allow" or "deny" or ""))
            return null;
        PermissionEffect? effect = parts[3] == "allow" ? PermissionEffect.Allow
            : parts[3] == "deny" ? PermissionEffect.Deny
            : null;
        return new PermissionCellChange(parts[0], kind, key, effect);
    }
}
