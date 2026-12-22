namespace WebWayCMS.Data.Services.Permissions;

/// <summary>What an <see cref="AccessChange"/> changed.</summary>
public enum AccessChangeKind
{
    /// <summary>A role was created (<see cref="AccessChange.RoleName"/>).</summary>
    RoleCreated = 0,

    /// <summary>A role was renamed from <see cref="AccessChange.RoleName"/> to <see cref="AccessChange.NewRoleName"/>.</summary>
    RoleRenamed = 1,

    /// <summary>A role was deleted (<see cref="AccessChange.RoleName"/>).</summary>
    RoleDeleted = 2,

    /// <summary>A user's roles at a scope changed (<see cref="AccessChange.RolesBefore"/>, <see cref="AccessChange.RolesAfter"/>).</summary>
    UserRolesChanged = 3,

    /// <summary>A permission rule was added (<see cref="AccessChange.RuleAfter"/>).</summary>
    RuleAdded = 4,

    /// <summary>A permission rule was removed (<see cref="AccessChange.RuleBefore"/>).</summary>
    RuleRemoved = 5,

    /// <summary>A permission rule changed (<see cref="AccessChange.RuleBefore"/>, <see cref="AccessChange.RuleAfter"/>).</summary>
    RuleChanged = 6,

    /// <summary>An API token limited to <see cref="AccessChange.TokenPermissions"/> was created.</summary>
    TokenCreated = 7,

    /// <summary>An API token limited to <see cref="AccessChange.TokenPermissions"/> was revoked.</summary>
    TokenRevoked = 8,
}
