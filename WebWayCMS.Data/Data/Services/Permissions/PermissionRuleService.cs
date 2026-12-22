using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Tenancy;

namespace WebWayCMS.Data.Services.Permissions;

/// <inheritdoc cref="IPermissionRuleService"/>
public sealed class PermissionRuleService : IPermissionRuleService
{
    public const string NotFoundMessage = "There is no permission rule with that id.";

    private readonly CatalogDbContext _catalog;
    private readonly CmsDbContext _content;
    private readonly ITenantMirror _mirror;
    private readonly IAccessChangeRecorder? _changes;
    private readonly IServiceScopeFactory _scopes;
    private readonly TimeProvider _clock;

    public PermissionRuleService(
        CatalogDbContext catalog, CmsDbContext content, ITenantMirror mirror, IServiceScopeFactory scopes, TimeProvider? clock = null,
        IAccessChangeRecorder? changes = null)
    {
        _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
        _content = content ?? throw new ArgumentNullException(nameof(content));
        _mirror = mirror ?? throw new ArgumentNullException(nameof(mirror));
        _scopes = scopes ?? throw new ArgumentNullException(nameof(scopes));
        _clock = clock ?? TimeProvider.System;
        _changes = changes;
    }

    public async Task<IReadOnlyList<PermissionRuleDTO>> ListRoleRulesAsync(CancellationToken ct = default)
        => await _catalog.Set<PermissionRuleDTO>().AsNoTracking().Where(r => r.NodeId == null)
            .OrderBy(r => r.RoleName).ThenBy(r => r.CreatedUtc).ToListAsync(ct);

    public async Task<IReadOnlyList<PermissionRuleDTO>> ListItemRulesAsync(Guid nodeId, CancellationToken ct = default)
        => await _content.Set<PermissionRuleDTO>().AsNoTracking().Where(r => r.NodeId == nodeId)
            .OrderBy(r => r.RoleName).ThenBy(r => r.CreatedUtc).ToListAsync(ct);

    public async Task<IReadOnlyList<PermissionRuleDTO>> ListItemRulesOfRoleAsync(string roleName, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(roleName);
        var name = roleName.Trim();
        // The node set carries the site filter, so the join keeps the current site's items.
        return await _content.Set<PermissionRuleDTO>().AsNoTracking()
            .Where(r => r.NodeId != null && r.RoleName == name)
            .Join(_content.Set<ContentNode>().AsNoTracking(), r => r.NodeId, n => (Guid?)n.Id, (r, n) => r)
            .OrderBy(r => r.CreatedUtc)
            .ToListAsync(ct);
    }

    public async Task<(bool Success, string? ErrorMessage)> AddAsync(PermissionRuleDTO rule, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(rule);
        if (Validate(rule) is { } error)
            return (false, error);

        var row = rule with
        {
            Id = rule.Id == Guid.Empty ? Guid.NewGuid() : rule.Id,
            RoleName = rule.RoleName.Trim(),
            CreatedUtc = _clock.GetUtcNow().UtcDateTime,
        };
        if (row.NodeId != null)
        {
            _content.Set<PermissionRuleDTO>().Add(row);
            await _content.SaveChangesAsync(ct);
            _changes?.Record(AccessChange.RuleAdded(row));
            return (true, null);
        }
        _catalog.Set<PermissionRuleDTO>().Add(row);
        await _catalog.SaveChangesAsync(ct);
        _changes?.Record(AccessChange.RuleAdded(row));
        await MirrorTenantsAsync(ct);
        return (true, null);
    }

    public async Task<(bool Success, string? ErrorMessage)> RemoveAsync(Guid id, CancellationToken ct = default)
    {
        var roleRule = await _catalog.Set<PermissionRuleDTO>().FirstOrDefaultAsync(r => r.Id == id && r.NodeId == null, ct);
        if (roleRule != null)
        {
            _catalog.Remove(roleRule);
            await _catalog.SaveChangesAsync(ct);
            _changes?.Record(AccessChange.RuleRemoved(roleRule));
            await MirrorTenantsAsync(ct);
            return (true, null);
        }
        var itemRule = await _content.Set<PermissionRuleDTO>().FirstOrDefaultAsync(r => r.Id == id && r.NodeId != null, ct);
        if (itemRule == null)
            return (false, NotFoundMessage);
        _content.Remove(itemRule);
        await _content.SaveChangesAsync(ct);
        _changes?.Record(AccessChange.RuleRemoved(itemRule));
        return (true, null);
    }

    public Task<(bool Success, string? ErrorMessage)> RenameRoleAsync(string oldName, string newName, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(oldName);
        if (string.IsNullOrWhiteSpace(newName) || newName.Trim().Length > PermissionRuleDTO.RoleNameMaxLength)
            return Task.FromResult<(bool, string?)>((false, "A role needs a name of at most 256 characters."));
        if (PermissionHolders.IsReserved(newName))
            return Task.FromResult<(bool, string?)>((false, ReservedMessage(newName)));
        var name = newName.Trim();
        return ApplyToRoleAsync(oldName, rows =>
        {
            foreach (var row in rows)
                row.RoleName = name;
        }, (set, rows) => { }, removes: false, ct);
    }

    public Task<(bool Success, string? ErrorMessage)> DeleteRoleAsync(string roleName, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(roleName);
        return ApplyToRoleAsync(roleName, _ => { }, (set, rows) => set.RemoveRange(rows), removes: true, ct);
    }

    /// <summary>What is wrong with <paramref name="rule"/>, or null when it is well formed.</summary>
    public static string? Validate(PermissionRuleDTO rule)
    {
        ArgumentNullException.ThrowIfNull(rule);
        if (string.IsNullOrWhiteSpace(rule.RoleName) || rule.RoleName.Trim().Length > PermissionRuleDTO.RoleNameMaxLength)
            return "A rule needs a role name of at most 256 characters.";
        if (string.IsNullOrWhiteSpace(rule.Permission) || rule.Permission.Length > PermissionRuleDTO.PermissionMaxLength
            || rule.Permission.Any(char.IsWhiteSpace))
            return "A rule needs a permission key of at most 128 characters, without spaces.";
        if (!Enum.IsDefined(rule.Effect) || !Enum.IsDefined(rule.Scope) || !Enum.IsDefined(rule.TargetKind)
            || !Enum.IsDefined(rule.Coverage) || (rule.VersionState is { } state && !Enum.IsDefined(state)))
            return "A rule has a value outside its allowed range.";
        if ((rule.Scope == PermissionRuleScope.System) != (rule.ScopeId == null) || rule.ScopeId == Guid.Empty)
            return "A system rule has no scope id; a tenant or site rule needs one.";
        if ((rule.TargetKind == PermissionTargetKind.Item) != (rule.NodeId is { } node && node != Guid.Empty)
            || (rule.TargetKind != PermissionTargetKind.Item && rule.NodeId != null))
            return "An item rule needs the item's id, and only an item rule has one.";
        if (rule.TargetKind != PermissionTargetKind.Item && rule.Coverage != PermissionItemCoverage.ItemAndDescendants)
            return "Only an item rule says which items it covers.";
        if (rule.TargetKind is PermissionTargetKind.Everything or PermissionTargetKind.Item)
        {
            if (rule.TargetKey != null)
                return "A rule on everything or on an item has no target key.";
        }
        else if (string.IsNullOrWhiteSpace(rule.TargetKey) || rule.TargetKey.Length > PermissionRuleDTO.TargetKeyMaxLength)
            return "A rule on a content type, field, widget or page type needs its key, of at most 200 characters.";
        else if (rule.TargetKind == PermissionTargetKind.Field && !IsFieldKey(rule.TargetKey))
            return "A field rule's key is \"{contentType}/{field}\".";
        if (rule.Culture?.Length > PermissionRuleDTO.CultureMaxLength || rule.Segment?.Length > PermissionRuleDTO.SegmentMaxLength)
            return "A rule's culture is at most 32 characters, and its segment at most 64.";
        return null;
    }

    /// <summary>The message for a reserved holder name taken as a role name.</summary>
    public static string ReservedMessage(string name) => $"'{name.Trim()}' is reserved for rules that apply to more than one role.";

    private static bool IsFieldKey(string key)
    {
        var parts = key.Split('/');
        return parts.Length == 2 && parts.All(p => p.Length > 0 && p.Trim() == p);
    }

    private async Task<(bool Success, string? ErrorMessage)> ApplyToRoleAsync(
        string roleName, Action<List<PermissionRuleDTO>> change, Action<DbSet<PermissionRuleDTO>, List<PermissionRuleDTO>> remove,
        bool removes, CancellationToken ct)
    {
        var name = roleName.Trim();
        var roleRules = await _catalog.Set<PermissionRuleDTO>().Where(r => r.NodeId == null && r.RoleName == name).ToListAsync(ct);
        var before = roleRules.Select(r => r with { }).ToList();
        change(roleRules);
        remove(_catalog.Set<PermissionRuleDTO>(), roleRules);
        await _catalog.SaveChangesAsync(ct);
        RecordRoleChanges(before, roleRules, removes);

        var failed = new List<string>();
        foreach (var tenant in await _catalog.Tenants.AsNoTracking().OrderBy(t => t.Name).ToListAsync(ct))
        {
            try
            {
                using var tenantScope = TenantOverrideScope.Use(tenant.Id);
                using var scope = _scopes.CreateScope();
                var content = scope.ServiceProvider.GetRequiredService<CmsDbContext>();
                var itemRules = await content.Set<PermissionRuleDTO>().Where(r => r.NodeId != null && r.RoleName == name).ToListAsync(ct);
                var itemsBefore = itemRules.Select(r => r with { }).ToList();
                change(itemRules);
                remove(content.Set<PermissionRuleDTO>(), itemRules);
                await content.SaveChangesAsync(ct);
                RecordRoleChanges(itemsBefore, itemRules, removes);
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                Serilog.Log.ForContext<PermissionRuleService>().Error(ex,
                    "The item rules of role {Role} could not be changed in the database of tenant {TenantId}.", name, tenant.Id);
                failed.Add(tenant.Name);
            }
        }
        await MirrorTenantsAsync(ct);
        return failed.Count == 0
            ? (true, null)
            : (false, $"The item rules of this role could not be changed in the database of: {string.Join(", ", failed)}.");
    }

    /// <summary>Records the committed rename (each rule before and after) or delete (each rule) of a role's rules.</summary>
    private void RecordRoleChanges(List<PermissionRuleDTO> before, List<PermissionRuleDTO> after, bool removes)
    {
        for (var i = 0; i < before.Count; i++)
            _changes?.Record(removes ? AccessChange.RuleRemoved(before[i]) : AccessChange.RuleChanged(before[i], after[i]));
    }

    /// <summary>Copies the role rules to every tenant database; a failure is logged, and the periodic run copies them.</summary>
    private async Task MirrorTenantsAsync(CancellationToken ct)
    {
        var tenants = await _catalog.Tenants.AsNoTracking().Where(t => t.Id != TenantDefaults.DefaultTenantId)
            .Select(t => t.Id).ToListAsync(ct);
        foreach (var tenantId in tenants)
            await _mirror.TryMirrorAsync(tenantId, ct);
    }
}
