using WebWayCMS.Data.Models;

namespace WebWayCMS.Data.Services.Permissions;

/// <summary>
/// One committed change to who may do what: a role, a user's roles, a permission rule or a limited API token. Only the
/// members its <see cref="Kind"/> names are set; build one with the factory methods.
/// </summary>
public sealed record AccessChange
{
    public AccessChangeKind Kind { get; init; }

    /// <summary>The role (its old name for a rename).</summary>
    public string? RoleName { get; init; }

    /// <summary>A renamed role's new name.</summary>
    public string? NewRoleName { get; init; }

    /// <summary>The user whose roles changed, or who owns the token.</summary>
    public string? UserId { get; init; }

    /// <summary>Where the user's roles changed: a site, a tenant, or everywhere (<see cref="PermissionRuleScope.System"/>).</summary>
    public PermissionRuleScope? Scope { get; init; }

    /// <summary>The site or tenant of <see cref="Scope"/>; null for <see cref="PermissionRuleScope.System"/>.</summary>
    public Guid? ScopeId { get; init; }

    /// <summary>The user's roles at the scope before the change.</summary>
    public IReadOnlyList<string>? RolesBefore { get; init; }

    /// <summary>The user's roles at the scope after the change.</summary>
    public IReadOnlyList<string>? RolesAfter { get; init; }

    /// <summary>The rule before the change.</summary>
    public PermissionRuleDTO? RuleBefore { get; init; }

    /// <summary>The rule after the change.</summary>
    public PermissionRuleDTO? RuleAfter { get; init; }

    /// <summary>The API token.</summary>
    public Guid? TokenId { get; init; }

    /// <summary>The permissions the API token is limited to.</summary>
    public IReadOnlyList<string>? TokenPermissions { get; init; }

    public static AccessChange RoleCreated(string roleName) => new() { Kind = AccessChangeKind.RoleCreated, RoleName = roleName };

    public static AccessChange RoleRenamed(string roleName, string newRoleName)
        => new() { Kind = AccessChangeKind.RoleRenamed, RoleName = roleName, NewRoleName = newRoleName };

    public static AccessChange RoleDeleted(string roleName) => new() { Kind = AccessChangeKind.RoleDeleted, RoleName = roleName };

    public static AccessChange UserRoles(
        string userId, PermissionRuleScope scope, Guid? scopeId, IEnumerable<string> before, IEnumerable<string> after) => new()
    {
        Kind = AccessChangeKind.UserRolesChanged,
        UserId = userId,
        Scope = scope,
        ScopeId = scopeId,
        RolesBefore = Sorted(before),
        RolesAfter = Sorted(after),
    };

    public static AccessChange RuleAdded(PermissionRuleDTO rule) => new() { Kind = AccessChangeKind.RuleAdded, RuleAfter = rule with { } };

    public static AccessChange RuleRemoved(PermissionRuleDTO rule) => new() { Kind = AccessChangeKind.RuleRemoved, RuleBefore = rule with { } };

    public static AccessChange RuleChanged(PermissionRuleDTO before, PermissionRuleDTO after)
        => new() { Kind = AccessChangeKind.RuleChanged, RuleBefore = before with { }, RuleAfter = after with { } };

    public static AccessChange TokenCreated(Guid tokenId, string userId, IEnumerable<string> permissions)
        => new() { Kind = AccessChangeKind.TokenCreated, TokenId = tokenId, UserId = userId, TokenPermissions = Sorted(permissions) };

    public static AccessChange TokenRevoked(Guid tokenId, string userId, IEnumerable<string> permissions)
        => new() { Kind = AccessChangeKind.TokenRevoked, TokenId = tokenId, UserId = userId, TokenPermissions = Sorted(permissions) };

    /// <summary>Whether two role lists name the same roles (case ignored).</summary>
    public static bool SameRoles(IEnumerable<string> a, IEnumerable<string> b)
        => Sorted(a).SequenceEqual(Sorted(b), StringComparer.OrdinalIgnoreCase);

    private static List<string> Sorted(IEnumerable<string> names)
        => names.Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase).ToList();
}
