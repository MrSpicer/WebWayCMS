using Microsoft.AspNetCore.Authorization;

namespace WebWayCMS.Services.Permissions;

/// <summary>
/// Authorizes a controller, action or page by a named permission on the current site, in place of a role check: a signed-in
/// user is needed, and the permission rules decide.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = true, Inherited = true)]
public sealed class RequirePermissionAttribute : AuthorizeAttribute
{
    /// <summary>The prefix of the policy names <see cref="PermissionPolicyProvider"/> builds.</summary>
    public const string PolicyPrefix = "wwc.permission:";

    public RequirePermissionAttribute(string permission)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(permission);
        Permission = permission;
        Policy = PolicyPrefix + permission;
    }

    /// <summary>The permission's key.</summary>
    public string Permission { get; }
}
