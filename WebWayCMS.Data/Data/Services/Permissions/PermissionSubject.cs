using System.Security.Claims;

namespace WebWayCMS.Data.Services.Permissions;

/// <summary>Who a permission is checked for: a user with the roles they have on the current site, or a visitor.</summary>
public sealed record PermissionSubject(string? UserId, IReadOnlySet<string> Roles, bool IsSignedIn, bool IsSystemAdmin)
{
    /// <summary>The claim a system Admin's principal carries (set with the site's roles at sign-in).</summary>
    public const string SystemAdminClaim = "wwc:system_admin";

    /// <summary>
    /// The claim a principal signed in with a limited API token carries: the permissions the token may use, separated by
    /// spaces. A token with full access has no such claim.
    /// </summary>
    public const string TokenPermissionsClaim = "wwc:token_permissions";

    /// <summary>The claim naming the API token a principal signed in with (MCP).</summary>
    public const string TokenIdClaim = "wwc:token_id";

    /// <summary>The permissions the subject may use at most (a limited API token's), or null for no limit.</summary>
    public IReadOnlySet<string>? Limit { get; init; }

    /// <summary>Whether a limit leaves out some permissions (a limit holding <c>*</c> leaves out none).</summary>
    public bool IsLimited => Limit != null && !Limit.Contains(ContentPermissions.All);

    /// <summary>A system Admin with no limit: every request is allowed.</summary>
    public bool HasAllRights => IsSystemAdmin && !IsLimited;

    /// <summary>Whether the subject's limit lets them use <paramref name="permission"/> at all (the rules still decide).</summary>
    public bool Permits(string permission) => !IsLimited || Limit!.Contains(permission);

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
        var limit = principal.FindFirstValue(TokenPermissionsClaim);
        return new PermissionSubject(principal.FindFirstValue(ClaimTypes.NameIdentifier), roles, true,
            principal.HasClaim(SystemAdminClaim, "true"))
        {
            Limit = limit?.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .ToHashSet(StringComparer.OrdinalIgnoreCase),
        };
    }
}
