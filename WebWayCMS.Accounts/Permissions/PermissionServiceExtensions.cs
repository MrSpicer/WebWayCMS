using System.Security.Claims;

using WebWayCMS.Data.Services.Permissions;

namespace WebWayCMS.Accounts.Permissions;

/// <summary>Questions about several named permissions at once.</summary>
public static class PermissionServiceExtensions
{
    /// <summary>
    /// Whether <paramref name="user"/> is allowed at least one of <paramref name="keys"/> on the current site; false without
    /// the service, or for no keys.
    /// </summary>
    public static async Task<bool> AllowsAnyAsync(
        this IPermissionService? permissions, ClaimsPrincipal? user, IEnumerable<string> keys, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(keys);
        if (permissions == null)
            return false;
        var subject = PermissionSubject.From(user);
        foreach (var key in keys)
            if ((await permissions.CheckAsync(subject, new PermissionRequest(key), ct)).Allowed)
                return true;
        return false;
    }
}
