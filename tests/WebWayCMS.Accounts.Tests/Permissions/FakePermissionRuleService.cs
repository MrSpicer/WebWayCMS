using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Permissions;

namespace WebWayCMS.Accounts.Tests.Permissions;

/// <summary>An in-memory rule store: role rules and item rules in one list, validated as the real one validates them.</summary>
public sealed class FakePermissionRuleService : IPermissionRuleService
{
    public List<PermissionRuleDTO> Rules { get; } = [];

    /// <summary>Item rules on items of the current site, for <see cref="ListItemRulesOfRoleAsync"/>.</summary>
    public HashSet<Guid> SiteItems { get; } = [];

    /// <summary>When set, every add fails with this message.</summary>
    public string? FailAdds { get; set; }

    public Task<IReadOnlyList<PermissionRuleDTO>> ListRoleRulesAsync(CancellationToken ct = default)
        => Task.FromResult<IReadOnlyList<PermissionRuleDTO>>(Rules.Where(r => r.NodeId == null).ToList());

    public Task<IReadOnlyList<PermissionRuleDTO>> ListItemRulesAsync(Guid nodeId, CancellationToken ct = default)
        => Task.FromResult<IReadOnlyList<PermissionRuleDTO>>(Rules.Where(r => r.NodeId == nodeId).ToList());

    public Task<IReadOnlyList<PermissionRuleDTO>> ListItemRulesOfRoleAsync(string roleName, CancellationToken ct = default)
        => Task.FromResult<IReadOnlyList<PermissionRuleDTO>>(Rules
            .Where(r => r.NodeId is { } node && SiteItems.Contains(node) && r.RoleName == roleName.Trim()).ToList());

    public Task<(bool Success, string? ErrorMessage)> AddAsync(PermissionRuleDTO rule, CancellationToken ct = default)
    {
        if (FailAdds != null)
            return Task.FromResult<(bool, string?)>((false, FailAdds));
        if (PermissionRuleService.Validate(rule) is { } error)
            return Task.FromResult<(bool, string?)>((false, error));
        Rules.Add(rule with { Id = rule.Id == Guid.Empty ? Guid.NewGuid() : rule.Id });
        return Task.FromResult<(bool, string?)>((true, null));
    }

    /// <summary>When set, every removal fails with this message.</summary>
    public string? FailRemoves { get; set; }

    public Task<(bool Success, string? ErrorMessage)> RemoveAsync(Guid id, CancellationToken ct = default)
        => Task.FromResult<(bool, string?)>(FailRemoves != null
            ? (false, FailRemoves)
            : Rules.RemoveAll(r => r.Id == id) > 0
                ? (true, null)
                : (false, PermissionRuleService.NotFoundMessage));

    public Task<(bool Success, string? ErrorMessage)> RenameRoleAsync(string oldName, string newName, CancellationToken ct = default)
        => throw new NotSupportedException();

    public Task<(bool Success, string? ErrorMessage)> DeleteRoleAsync(string roleName, CancellationToken ct = default)
        => throw new NotSupportedException();
}
