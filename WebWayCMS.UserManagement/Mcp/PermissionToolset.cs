using System.ComponentModel;

using ModelContextProtocol;
using ModelContextProtocol.Server;

using WebWayCMS.Accounts;
using WebWayCMS.Accounts.Permissions;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Permissions;
using WebWayCMS.Data.Services.Users;
using WebWayCMS.Services.Permissions;

namespace WebWayCMS.Mcp;

/// <summary>
/// MCP tools for permission rules: what the role matrix and an item's Permissions screen do. Each needs
/// <c>roles.manage</c>, and each change is checked as on those screens (<see cref="IPermissionRuleAdmin"/>): an Allow needs the
/// caller to hold that permission there, only a system Admin may widen a role the caller has, global rules need a system Admin
/// and tenant rules a tenant Admin. A rule on an item the caller may not view answers as if the item did not exist.
/// </summary>
[McpServerToolType]
public sealed class PermissionToolset
{
    public const string RoleOrItemMessage = "Give either a role or an item's nodeId.";
    public const string WhoMessage = "Give either a role or a user's email.";

    private readonly IPermissionRuleAdmin _admin;
    private readonly IPermissionRuleService _rules;
    private readonly IPermissionCatalogue _catalogue;
    private readonly IItemPermissions _items;
    private readonly IUserAdminService _users;
    private readonly IMcpCaller _caller;
    private readonly IPermissionService? _permissions;

    public PermissionToolset(
        IPermissionRuleAdmin admin,
        IPermissionRuleService rules,
        IPermissionCatalogue catalogue,
        IItemPermissions items,
        IUserAdminService users,
        IMcpCaller caller,
        IPermissionService? permissions = null)
    {
        _admin = admin ?? throw new ArgumentNullException(nameof(admin));
        _rules = rules ?? throw new ArgumentNullException(nameof(rules));
        _catalogue = catalogue ?? throw new ArgumentNullException(nameof(catalogue));
        _items = items ?? throw new ArgumentNullException(nameof(items));
        _users = users ?? throw new ArgumentNullException(nameof(users));
        _caller = caller ?? throw new ArgumentNullException(nameof(caller));
        _permissions = permissions;
    }

    [McpServerTool(Name = "list_permissions", ReadOnly = true, OpenWorld = false)]
    [Description("Lists every permission (content actions such as content.view or content.publish, which apply to a target, and named permissions such as users.manage, which don't; * is all of them) and every target a rule can be on: everything, each content type and its fields, each widget and page type and their settings (fields keyed {widget}/{setting}). An item is named by its nodeId instead.")]
    public async Task<McpPermissionCatalogue> ListPermissions(CancellationToken ct = default)
    {
        await RequireManageAsync(ct);
        var permissions = _catalogue.Permissions
            .Select(p => new McpPermissionInfo(p.Key, p.DisplayName,
                p.Kind == PermissionKind.ContentAction ? "content action" : "named", p.Module))
            .ToList();
        var targets = (await _catalogue.GetTargetsAsync(ct))
            .Select(t => new McpPermissionTarget(t.Kind.ToString().ToLowerInvariant(), t.Key, t.DisplayName, t.ContentType))
            .ToList();
        return new McpPermissionCatalogue(permissions, targets);
    }

    [McpServerTool(Name = "list_permission_rules", ReadOnly = true, OpenWorld = false)]
    [Description("Lists the rules of a role (its rules at every scope, and its rules on items of this site you may view), or the rules set on one item. Give one of role or nodeId. Roles include the reserved 'Everyone' and 'Signed-in users'.")]
    public async Task<IReadOnlyList<McpPermissionRule>> ListPermissionRules(
        [Description("A role's name.")] string? role = null,
        [Description("An item's node id.")] Guid? nodeId = null,
        CancellationToken ct = default)
    {
        await RequireManageAsync(ct);
        if (string.IsNullOrWhiteSpace(role) == (nodeId == null))
            throw new McpException(RoleOrItemMessage);
        if (nodeId is { } node)
        {
            await RequireItemAsync(node, ct);
            return (await _rules.ListItemRulesAsync(node, ct)).Select(McpPermissionRule.From).ToList();
        }

        var name = await RoleAsync(role!, ct);
        var roleRules = (await _rules.ListRoleRulesAsync(ct))
            .Where(r => string.Equals(r.RoleName, name, StringComparison.OrdinalIgnoreCase));
        var itemRules = new List<PermissionRuleDTO>();
        var visible = new Dictionary<Guid, bool>();
        foreach (var rule in await _rules.ListItemRulesOfRoleAsync(name, ct))
        {
            var item = rule.NodeId.GetValueOrDefault();
            if (!visible.TryGetValue(item, out var allowed))
                visible[item] = allowed = await _items.AllowsAsync(_caller.User!, ContentPermissions.View, item, null, ct);
            if (allowed)
                itemRules.Add(rule);
        }
        return roleRules.Concat(itemRules).Select(McpPermissionRule.From).ToList();
    }

    [McpServerTool(Name = "set_permission_rule", Destructive = false, OpenWorld = false)]
    [Description("Sets a rule: allow or deny a role a permission on a target, at a scope, with optional conditions. A rule that says the same (same role, permission, target, scope and conditions) has its effect changed instead of a second one being added. On a target with no rule a role inherits from wider targets (an item's parents, its content type, everything) and scopes; with no rule at all, published content may be viewed and everything else is denied. Returns the rule as stored.")]
    public async Task<McpPermissionRule> SetPermissionRule(
        [Description("The role's name ('Everyone' and 'Signed-in users' are reserved roles).")] string role,
        [Description("The permission key (from list_permissions), or * for all.")] string permission,
        [Description("allow or deny.")] string effect,
        [Description("What the rule is on: everything (default), contenttype, field, widget or pagetype. Ignored with nodeId.")] string target = "everything",
        [Description("The content type, field ({contentType}/{field}), widget or page type key. Not for everything or an item.")] string? targetKey = null,
        [Description("An item's node id: the rule is on that item.")] Guid? nodeId = null,
        [Description("For an item rule: itemanddescendants (default), item or descendants.")] string? coverage = null,
        [Description("site (default), tenant (a tenant Admin) or global (a system Admin). An item rule is always a site rule.")] string scope = "site",
        [Description("Only content the user created.")] bool ownContentOnly = false,
        [Description("Only this language (a culture such as fr; empty for the default).")] string? culture = null,
        [Description("Only this segment.")] string? segment = null,
        [Description("Only versions in this state: Draft, InReview, Approved or Published.")] string? versionState = null,
        CancellationToken ct = default)
    {
        await RequireManageAsync(ct);
        var rule = new PermissionRuleDTO
        {
            RoleName = role ?? string.Empty,
            Permission = permission?.Trim() ?? string.Empty,
            Effect = ParseEffect(effect),
            Scope = nodeId == null ? ParseScope(scope) : PermissionRuleScope.Site,
            TargetKind = nodeId == null ? ParseTarget(target) : PermissionTargetKind.Item,
            TargetKey = nodeId == null ? NullIfBlank(targetKey) : null,
            NodeId = nodeId,
            Coverage = nodeId == null ? PermissionItemCoverage.ItemAndDescendants : ParseCoverage(coverage),
            OwnContentOnly = ownContentOnly,
            Culture = culture?.Trim(),
            Segment = NullIfBlank(segment),
            VersionState = ParseState(versionState),
        };
        var (success, error, stored) = await _admin.SetRuleAsync(_caller.User!, rule, ct);
        if (!success)
            throw new McpException(error ?? PermissionRuleAdmin.NotAllowedMessage);
        return McpPermissionRule.From(stored!);
    }

    [McpServerTool(Name = "remove_permission_rule", Destructive = true, OpenWorld = false)]
    [Description("Removes a rule by its id (from list_permission_rules). For a rule on an item, also give the item's nodeId. Removing a Deny needs you to hold what it denied.")]
    public async Task<McpDeleteResult> RemovePermissionRule(
        [Description("The rule's id.")] Guid ruleId,
        [Description("The item's node id, for a rule on an item.")] Guid? nodeId = null,
        CancellationToken ct = default)
    {
        await RequireManageAsync(ct);
        var (success, error) = await _admin.RemoveRuleAsync(_caller.User!, ruleId, nodeId, ct);
        if (!success)
            throw new McpException(error ?? PermissionRuleAdmin.RuleNotFoundMessage);
        return new McpDeleteResult(true);
    }

    [McpServerTool(Name = "explain_permission", ReadOnly = true, OpenWorld = false)]
    [Description("Explains whether a role, or a user (by email), may use a permission on a target or an item, and which rule decides it. Give one of role or userEmail.")]
    public async Task<McpPermissionExplanation> ExplainPermission(
        [Description("The permission key.")] string permission,
        [Description("A role's name.")] string? role = null,
        [Description("A user's email.")] string? userEmail = null,
        [Description("everything (default), contenttype, field, widget or pagetype. Ignored with nodeId.")] string target = "everything",
        [Description("The content type, field, widget or page type key.")] string? targetKey = null,
        [Description("An item's node id: explain the permission on that item.")] Guid? nodeId = null,
        CancellationToken ct = default)
    {
        await RequireManageAsync(ct);
        if (string.IsNullOrWhiteSpace(role) == string.IsNullOrWhiteSpace(userEmail))
            throw new McpException(WhoMessage);
        if (string.IsNullOrWhiteSpace(permission))
            throw new McpException("Give a permission key.");
        PermissionRequest request;
        if (nodeId is { } node)
        {
            await RequireItemAsync(node, ct);
            request = await _items.RequestForAsync(permission.Trim(), node, null, ct) ?? throw NotFound(node);
        }
        else
        {
            request = await _admin.RequestForAsync(permission.Trim(), ParseTarget(target), NullIfBlank(targetKey), ct);
        }

        var explanation = await _admin.ExplainAsync(_caller.User!, new PermissionExplainSubject(role, userEmail), request, ct);
        if (explanation.ErrorMessage != null || explanation.Decision is not { } decision)
            throw new McpException(explanation.ErrorMessage ?? PermissionRuleAdmin.NotAllowedMessage);
        return new McpPermissionExplanation(
            decision.Allowed,
            decision.Reason.ToString(),
            decision.Rule == null ? null : McpPermissionRule.From(decision.Rule),
            explanation.RuleItem?.Title,
            explanation.RuleOnParent);
    }

    /// <summary>The name a scope goes by in the tools: <c>site</c>, <c>tenant</c> or <c>global</c>.</summary>
    internal static string ScopeName(PermissionRuleScope scope) => scope switch
    {
        PermissionRuleScope.System => "global",
        PermissionRuleScope.Tenant => "tenant",
        _ => "site",
    };

    /// <summary>The name a coverage goes by in the tools.</summary>
    internal static string CoverageName(PermissionItemCoverage coverage) => coverage.ToString().ToLowerInvariant();

    private static PermissionRuleScope ParseScope(string? value) => value?.Trim().ToLowerInvariant() switch
    {
        null or "" or "site" => PermissionRuleScope.Site,
        "tenant" => PermissionRuleScope.Tenant,
        "global" => PermissionRuleScope.System,
        _ => throw new McpException($"Unknown scope '{value}': use site, tenant or global."),
    };

    private static PermissionTargetKind ParseTarget(string? value) => value?.Trim().ToLowerInvariant() switch
    {
        null or "" or "everything" => PermissionTargetKind.Everything,
        "contenttype" => PermissionTargetKind.ContentType,
        "field" => PermissionTargetKind.Field,
        "widget" => PermissionTargetKind.Widget,
        "pagetype" => PermissionTargetKind.PageType,
        _ => throw new McpException($"Unknown target '{value}': use everything, contenttype, field, widget or pagetype (or give a nodeId)."),
    };

    private static PermissionEffect ParseEffect(string? value) => value?.Trim().ToLowerInvariant() switch
    {
        "allow" => PermissionEffect.Allow,
        "deny" => PermissionEffect.Deny,
        _ => throw new McpException($"Unknown effect '{value}': use allow or deny."),
    };

    private static PermissionItemCoverage ParseCoverage(string? value) => value?.Trim().ToLowerInvariant() switch
    {
        null or "" or "itemanddescendants" => PermissionItemCoverage.ItemAndDescendants,
        "item" => PermissionItemCoverage.Item,
        "descendants" => PermissionItemCoverage.Descendants,
        _ => throw new McpException($"Unknown coverage '{value}': use itemanddescendants, item or descendants."),
    };

    private static ContentVersionState? ParseState(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;
        return Enum.TryParse<ContentVersionState>(value.Trim(), ignoreCase: true, out var state)
            && Enum.IsDefined(state) && !int.TryParse(value, out _)
            ? state
            : throw new McpException($"Unknown version state '{value}': use Draft, InReview, Approved or Published.");
    }

    private static string? NullIfBlank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private Task RequireManageAsync(CancellationToken ct)
        => McpToolHelpers.RequirePermissionAsync(_caller, _permissions, AccountsPermissions.ManageRoles, ct);

    /// <summary>Refuses an item the caller may not view, as if it did not exist.</summary>
    private async Task RequireItemAsync(Guid nodeId, CancellationToken ct)
    {
        if (!await _items.AllowsAsync(_caller.User!, ContentPermissions.View, nodeId, null, ct))
            throw NotFound(nodeId);
    }

    /// <summary>The role's stored name, a reserved name as it is; an unknown role is refused.</summary>
    private async Task<string> RoleAsync(string role, CancellationToken ct)
    {
        var name = role.Trim();
        if (PermissionHolders.IsReserved(name))
            return name;
        return (await _users.ListRolesAsync(ct)).Select(r => r.Name)
            .FirstOrDefault(r => string.Equals(r, name, StringComparison.OrdinalIgnoreCase))
            ?? throw new McpException(string.Format(PermissionRuleAdmin.UnknownRoleMessage, name));
    }

    private static McpException NotFound(Guid nodeId) => new($"No item found with id '{nodeId}'.");
}
