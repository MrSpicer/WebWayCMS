using WebWayCMS.Data.Models;

namespace WebWayCMS.Data.Services.Permissions;

/// <summary>
/// Reads and writes permission rules. Role rules are kept in the main database and copied to the tenant databases;
/// item rules are kept in the database of the current tenant, where their item is.
/// </summary>
public interface IPermissionRuleService
{
    /// <summary>Every role rule (rules without an item), by role.</summary>
    Task<IReadOnlyList<PermissionRuleDTO>> ListRoleRulesAsync(CancellationToken ct = default);

    /// <summary>The rules of one item of the current tenant.</summary>
    Task<IReadOnlyList<PermissionRuleDTO>> ListItemRulesAsync(Guid nodeId, CancellationToken ct = default);

    /// <summary>The item rules for <paramref name="roleName"/> on items of the current site.</summary>
    Task<IReadOnlyList<PermissionRuleDTO>> ListItemRulesOfRoleAsync(string roleName, CancellationToken ct = default);

    /// <summary>Adds a rule; an empty id gets a new one. Refused with a message when the rule is not well formed.</summary>
    Task<(bool Success, string? ErrorMessage)> AddAsync(PermissionRuleDTO rule, CancellationToken ct = default);

    /// <summary>Removes the rule with <paramref name="id"/>, a role rule or an item rule of the current tenant.</summary>
    Task<(bool Success, string? ErrorMessage)> RemoveAsync(Guid id, CancellationToken ct = default);

    /// <summary>
    /// Moves every rule of a role to its new name, in the main database and in each tenant database. A tenant database
    /// that can't be reached is named in the message; its role rules follow at its next copy.
    /// </summary>
    Task<(bool Success, string? ErrorMessage)> RenameRoleAsync(string oldName, string newName, CancellationToken ct = default);

    /// <summary>Deletes every rule of a role, in the main database and in each tenant database.</summary>
    Task<(bool Success, string? ErrorMessage)> DeleteRoleAsync(string roleName, CancellationToken ct = default);
}
