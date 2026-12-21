using System.Security.Claims;

namespace WebWayCMS.Data.Services.Permissions;

/// <summary>Who a permission is checked for: a user with the roles they have on the current site, or a visitor.</summary>
public sealed record PermissionSubject(string? UserId, IReadOnlySet<string> Roles, bool IsSignedIn, bool IsSystemAdmin)
{
    /// <summary>The claim a system Admin's principal carries (set with the site's roles at sign-in).</summary>
    public const string SystemAdminClaim = "wwc:system_admin";

    /// <summary>A visitor who is not signed in.</summary>
    public static PermissionSubject Anonymous { get; } = new(null, new HashSet<string>(), false, false);

    /// <summary>The subject of <paramref name="principal"/>, whose role claims are those of the current site.</summary>
    public static PermissionSubject From(ClaimsPrincipal? principal)
    {
        if (principal?.Identity?.IsAuthenticated != true)
            return Anonymous;
        var roles = principal.Identities
            .SelectMany(i => i.Claims.Where(c => c.Type == i.RoleClaimType || c.Type == ClaimTypes.Role))
            .Select(c => c.Value)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        return new PermissionSubject(principal.FindFirstValue(ClaimTypes.NameIdentifier), roles, true,
            principal.HasClaim(SystemAdminClaim, "true"));
    }
}
