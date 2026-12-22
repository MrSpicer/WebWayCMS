using Microsoft.Extensions.DependencyInjection;

using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Permissions;

namespace WebWayCMS;

/// <summary>How a module or the host declares its permissions and the rules installations start with.</summary>
public static class CmsPermissionBuilderExtensions
{
    /// <summary>
    /// Declares a named permission (one without a target). <paramref name="key"/> is stored in rules: never change it.
    /// Two declarations of one key stop the startup.
    /// </summary>
    public static IWebWayCmsBuilder AddPermission(this IWebWayCmsBuilder cms, string key, string displayName, string module)
    {
        ArgumentNullException.ThrowIfNull(cms);
        cms.Services.AddSingleton(new PermissionDefinition(key, displayName, PermissionKind.Named, module));
        return cms;
    }

    /// <summary>Declares a system-wide rule that installations start with; it is applied once, never over an admin's change.</summary>
    public static IWebWayCmsBuilder AddDefaultPermissionRule(this IWebWayCmsBuilder cms, PermissionDefaultRule rule)
    {
        ArgumentNullException.ThrowIfNull(cms);
        ArgumentNullException.ThrowIfNull(rule);
        cms.Services.AddSingleton(rule);
        return cms;
    }

    /// <summary>Declares a rule allowing <paramref name="permission"/> to <paramref name="roleName"/> on everything.</summary>
    public static IWebWayCmsBuilder AddDefaultPermissionRule(this IWebWayCmsBuilder cms, string roleName, string permission)
        => cms.AddDefaultPermissionRule(new PermissionDefaultRule(roleName, permission, PermissionEffect.Allow));
}
