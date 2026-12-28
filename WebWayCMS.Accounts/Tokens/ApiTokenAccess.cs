using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Permissions;

namespace WebWayCMS.Data.Services;

/// <summary>Describes what an API token may use, for the token lists.</summary>
public static class ApiTokenAccess
{
    /// <summary>
    /// What <paramref name="token"/> may use: "Full access", "Read only" or its permissions' names (a key the catalogue no
    /// longer lists is shown as is), each text through <paramref name="translate"/>.
    /// </summary>
    public static string Describe(ApiTokenDTO token, IReadOnlyList<PermissionDefinition> catalogue, Func<string, string> translate)
    {
        ArgumentNullException.ThrowIfNull(token);
        ArgumentNullException.ThrowIfNull(catalogue);
        ArgumentNullException.ThrowIfNull(translate);
        var permissions = ApiTokenRules.ParsePermissions(token.Permissions);
        if (permissions == null)
            return translate("Full access");
        if (permissions.SequenceEqual(ApiTokenRules.ReadOnlyPermissions, StringComparer.OrdinalIgnoreCase))
            return translate("Read only");
        return string.Join(", ", permissions.Select(key =>
            catalogue.FirstOrDefault(p => string.Equals(p.Key, key, StringComparison.OrdinalIgnoreCase)) is { } known
                ? translate(known.DisplayName)
                : key));
    }
}
