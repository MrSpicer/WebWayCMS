using System.Security.Claims;

using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Permissions;

namespace WebWayCMS.Accounts.Permissions;

/// <summary>
/// What the permission screens (and tools) do with rules, on behalf of a user who manages roles: a role's matrix, changes to
/// its cells, item rules, copying a role, and explaining a decision. Every change is checked for delegation: adding an Allow
/// (or removing a Deny) needs the user to hold that permission on that target, and only a system Admin may widen a role the
/// user belongs to (Everyone and Signed-in users included). Global rules need a system Admin, tenant rules an Admin of the
/// whole tenant, site rules are the current site's. Messages are English; they are translated where shown.
/// </summary>
public interface IPermissionRuleAdmin
{
    /// <summary>The scopes <paramref name="actor"/> may manage: the site, the tenant (a tenant Admin), global (a system Admin).</summary>
    Task<IReadOnlyList<PermissionRuleScope>> ScopesAsync(ClaimsPrincipal actor, CancellationToken ct = default);

    /// <summary>
    /// The <paramref name="tab"/> of <paramref name="roleName"/>'s matrix at <paramref name="scope"/> (the first scope the
    /// user may manage when they may not manage that one).
    /// </summary>
    Task<PermissionMatrix> GetMatrixAsync(
        ClaimsPrincipal actor, string roleName, PermissionMatrixTab tab, PermissionRuleScope scope, CancellationToken ct = default);

    /// <summary>Sets cells of <paramref name="roleName"/>'s matrix at <paramref name="scope"/>; each change is checked on its own.</summary>
    Task<PermissionChangeResult> SetCellsAsync(
        ClaimsPrincipal actor, string roleName, PermissionRuleScope scope, IReadOnlyList<PermissionCellChange> changes,
        CancellationToken ct = default);

    /// <summary>Adds a rule (a conditional or an item rule); a tenant or site rule without a scope id gets the current one.</summary>
    Task<(bool Success, string? ErrorMessage)> AddRuleAsync(ClaimsPrincipal actor, PermissionRuleDTO rule, CancellationToken ct = default);

    /// <summary>
    /// Adds <paramref name="rule"/>, or changes the effect of the rule that already says the same for the same role, target,
    /// scope and conditions (so there is never a second one). Checked as an add, and when it replaces a Deny with an Allow also
    /// as that Deny's removal. Returns the rule as stored.
    /// </summary>
    Task<(bool Success, string? ErrorMessage, PermissionRuleDTO? Rule)> SetRuleAsync(
        ClaimsPrincipal actor, PermissionRuleDTO rule, CancellationToken ct = default);

    /// <summary>Removes a role rule, or with <paramref name="nodeId"/> a rule of that item.</summary>
    Task<(bool Success, string? ErrorMessage)> RemoveRuleAsync(
        ClaimsPrincipal actor, Guid ruleId, Guid? nodeId = null, CancellationToken ct = default);

    /// <summary>
    /// The rules of <paramref name="nodeId"/> as a grid: a row per role, then Signed-in users and Everyone, a cell per column.
    /// Null when the user may not manage roles or may not view the item.
    /// </summary>
    Task<ItemPermissionGrid?> GetItemGridAsync(
        ClaimsPrincipal actor, Guid nodeId, IReadOnlyList<ItemPermissionColumn> columns, CancellationToken ct = default);

    /// <summary>
    /// Sets cells of <paramref name="nodeId"/>'s grid (<see cref="GetItemGridAsync"/>); each change is checked on its own, as
    /// <see cref="SetRuleAsync"/> and <see cref="RemoveRuleAsync"/> check it. A cell that already says so is left alone.
    /// </summary>
    Task<PermissionChangeResult> SetItemCellsAsync(
        ClaimsPrincipal actor, Guid nodeId, IReadOnlyList<ItemPermissionCellChange> changes, CancellationToken ct = default);

    /// <summary>
    /// Creates <paramref name="newRole"/> with a copy of <paramref name="sourceRole"/>'s rules: its role rules at the scopes
    /// the user may manage, and its rules on items of this site. Rules the user may not grant are left out; members are not copied.
    /// </summary>
    Task<PermissionCopyResult> CopyRoleAsync(ClaimsPrincipal actor, string sourceRole, string newRole, CancellationToken ct = default);

    /// <summary>
    /// The request a rule on a target stands for (everything, a content type, a field, a widget or a page type), to explain;
    /// an item's request comes from <see cref="IItemPermissions.RequestForAsync"/>.
    /// </summary>
    Task<PermissionRequest> RequestForAsync(string permission, PermissionTargetKind kind, string? key, CancellationToken ct = default);

    /// <summary>Whether <paramref name="who"/> may use <paramref name="request"/>'s permission there, and which rule decided.</summary>
    Task<PermissionExplanation> ExplainAsync(
        ClaimsPrincipal actor, PermissionExplainSubject who, PermissionRequest request, CancellationToken ct = default);
}
