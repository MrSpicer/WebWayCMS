using WebWayCMS.Data.Models;

namespace WebWayCMS.Accounts.Permissions;

/// <summary>
/// One tab of a role's rules at one scope: <see cref="Rows"/> by <see cref="Columns"/>, and the role's rules with a
/// condition (own content, language, segment, state) that apply on this site, which the grid does not show.
/// <see cref="Scopes"/> are the scopes the user may manage.
/// </summary>
public sealed record PermissionMatrix(
    string RoleName,
    PermissionMatrixTab Tab,
    PermissionRuleScope Scope,
    IReadOnlyList<PermissionRuleScope> Scopes,
    IReadOnlyList<PermissionMatrixColumn> Columns,
    IReadOnlyList<PermissionMatrixRow> Rows,
    IReadOnlyList<PermissionRuleDTO> ConditionalRules);
