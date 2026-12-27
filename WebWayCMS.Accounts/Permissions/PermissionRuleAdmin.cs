using System.Security.Claims;

using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Permissions;
using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Data.Services.Tenancy;
using WebWayCMS.Data.Services.Users;
using WebWayCMS.Services.Permissions;
using WebWayCMS.Users;

namespace WebWayCMS.Accounts.Permissions;

/// <inheritdoc />
public sealed class PermissionRuleAdmin : IPermissionRuleAdmin
{
    public const string NotAllowedMessage = "You are not allowed to manage roles and permissions.";
    public const string GlobalScopeMessage = "Only a system Admin may change global rules.";
    public const string TenantScopeMessage = "Only an Admin of the whole tenant may change its rules.";
    public const string SiteScopeMessage = "The rules of another site are changed on that site.";
    public const string UnknownRoleMessage = "There is no role named '{0}'.";
    public const string OwnRoleMessage = "You can't widen the rights of '{0}': it applies to you.";
    public const string NotHeldMessage = "You can't grant '{0}' there: you don't hold it yourself.";
    public const string NotACellMessage = "A matrix cell is a rule on everything, a content type, a field, a widget or a page type.";
    public const string RuleNotFoundMessage = "There is no such rule.";
    public const string ItemNotFoundMessage = "There is no item with that id.";
    public const string UnknownUserMessage = "No user has the email '{0}'.";
    public const string UserCannotSignInMessage = "'{0}' can't sign in (locked out, deleted or not confirmed), so they hold no rights.";
    public const string ExplainWhoMessage = "Choose a role or a user to explain.";
    public const string AllPermissionsName = "All permissions";

    private static readonly PermissionTargetKind[] CellKinds =
    [
        PermissionTargetKind.Everything, PermissionTargetKind.ContentType, PermissionTargetKind.Field,
        PermissionTargetKind.Widget, PermissionTargetKind.PageType,
    ];

    private readonly IPermissionRuleService _rules;
    private readonly IPermissionService _permissions;
    private readonly IPermissionCatalogue _catalogue;
    private readonly ISiteGrantService _grants;
    private readonly IItemPermissions _items;
    private readonly IUserAdminService _users;
    private readonly IUserPrincipalSource _principals;
    private readonly ISiteContext? _site;
    private readonly ITenantContext? _tenant;
    private IReadOnlyList<PermissionTarget>? _targets;

    public PermissionRuleAdmin(
        IPermissionRuleService rules,
        IPermissionService permissions,
        IPermissionCatalogue catalogue,
        ISiteGrantService grants,
        IItemPermissions items,
        IUserAdminService users,
        IUserPrincipalSource principals,
        ISiteContext? site = null,
        ITenantContext? tenant = null)
    {
        _rules = rules ?? throw new ArgumentNullException(nameof(rules));
        _permissions = permissions ?? throw new ArgumentNullException(nameof(permissions));
        _catalogue = catalogue ?? throw new ArgumentNullException(nameof(catalogue));
        _grants = grants ?? throw new ArgumentNullException(nameof(grants));
        _items = items ?? throw new ArgumentNullException(nameof(items));
        _users = users ?? throw new ArgumentNullException(nameof(users));
        _principals = principals ?? throw new ArgumentNullException(nameof(principals));
        _site = site;
        _tenant = tenant;
    }

    private Guid? SiteId => _site?.SiteId;

    private Guid? TenantId => _tenant?.TenantId;

    public async Task<IReadOnlyList<PermissionRuleScope>> ScopesAsync(ClaimsPrincipal actor, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(actor);
        var scopes = new List<PermissionRuleScope>();
        if (SiteId != null)
            scopes.Add(PermissionRuleScope.Site);
        if (TenantId is { } tenant && await _grants.IsTenantAdminAsync(actor, tenant, ct))
            scopes.Add(PermissionRuleScope.Tenant);
        if (await _grants.IsSystemAdminAsync(actor, ct))
            scopes.Add(PermissionRuleScope.System);
        return scopes;
    }

    // ─── Matrix ───────────────────────────────────────────────────────────────

    public async Task<PermissionMatrix> GetMatrixAsync(
        ClaimsPrincipal actor, string roleName, PermissionMatrixTab tab, PermissionRuleScope scope, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentException.ThrowIfNullOrWhiteSpace(roleName);
        var scopes = await ScopesAsync(actor, ct);
        if (!scopes.Contains(scope))
            scope = scopes.Count > 0 ? scopes[0] : PermissionRuleScope.Site;
        var scopeId = ScopeIdOf(scope);
        var roleRules = await _rules.ListRoleRulesAsync(ct);
        var mine = roleRules.Where(r => SameRole(r.RoleName, roleName)).ToList();
        var cellRules = mine.Where(r => !HasCondition(r) && r.Scope == scope && Nullable.Equals(r.ScopeId, scopeId)).ToList();
        var wider = roleRules.Where(r => r.Scope <= scope).ToList();
        var shared = new PermissionRuleSet(wider);
        var holder = HolderOf(roleName);
        var columns = ColumnsOf(tab);

        var rows = new List<PermissionMatrixRow>();
        foreach (var (kind, key, name, group, permissions) in await RowsOfAsync(tab, columns, mine.Where(r => !HasCondition(r)).ToList(), ct))
        {
            var cells = new List<PermissionMatrixCell>();
            foreach (var permission in permissions)
            {
                var own = cellRules.Where(r => IsCell(r, permission, kind, key)).ToList();
                var set = own.Count == 0 ? shared : new PermissionRuleSet(wider.Except(own));
                var request = await TemplateAsync(kind, key, ct) with { Permission = permission };
                cells.Add(new PermissionMatrixCell(permission, EffectOf(own),
                    set.Evaluate(holder, request, TenantId, SiteId).Allowed));
            }
            rows.Add(new PermissionMatrixRow(kind, key, name, group, cells));
        }

        var conditional = mine.Where(r => HasCondition(r) && AppliesHere(r)).ToList();
        return new PermissionMatrix(roleName.Trim(), tab, scope, scopes, columns, rows, conditional);
    }

    private static IReadOnlyList<PermissionMatrixColumn> ColumnsOf(PermissionMatrixTab tab)
    {
        var all = new PermissionMatrixColumn(ContentPermissions.All, AllPermissionsName);
        return tab switch
        {
            PermissionMatrixTab.ContentTypes =>
                [all, .. ContentPermissions.Definitions.Select(d => new PermissionMatrixColumn(d.Key, d.DisplayName))],
            PermissionMatrixTab.Widgets or PermissionMatrixTab.PageTypes =>
            [
                all,
                new(ContentPermissions.View, "View"),
                new(ContentPermissions.Create, "Use"),
                new(ContentPermissions.Edit, "Configure"),
                new(ContentPermissions.Delete, "Delete"),
            ],
            PermissionMatrixTab.Fields => [all, new(ContentPermissions.View, "View"), new(ContentPermissions.Edit, "Edit")],
            _ => [new(string.Empty, "Rule")],
        };
    }

    /// <summary>
    /// The rows of <paramref name="tab"/>: the catalogue's targets (or named permissions), then any the role's own rules
    /// (<paramref name="rules"/>) name that the catalogue does not list (a registry screen, a removed module), so every rule
    /// shows somewhere.
    /// </summary>
    private async Task<IReadOnlyList<(PermissionTargetKind Kind, string? Key, string Name, string? Group, IReadOnlyList<string> Permissions)>> RowsOfAsync(
        PermissionMatrixTab tab, IReadOnlyList<PermissionMatrixColumn> columns, IReadOnlyList<PermissionRuleDTO> rules, CancellationToken ct)
    {
        if (tab == PermissionMatrixTab.Named)
        {
            var named = _catalogue.Permissions.Where(p => p.Kind == PermissionKind.Named).ToList();
            var unknown = rules
                .Where(r => r.TargetKind == PermissionTargetKind.Everything && r.Permission != ContentPermissions.All
                    && _catalogue.Find(r.Permission) == null)
                .Select(r => r.Permission)
                .Distinct(StringComparer.OrdinalIgnoreCase);
            return named.Select(p => (PermissionTargetKind.Everything, (string?)null, p.DisplayName, (string?)p.Module, (IReadOnlyList<string>)[p.Key]))
                .Concat(unknown.Select(key => (PermissionTargetKind.Everything, (string?)null, key, (string?)null, (IReadOnlyList<string>)[key])))
                .ToList();
        }
        var kind = tab switch
        {
            PermissionMatrixTab.ContentTypes => PermissionTargetKind.ContentType,
            PermissionMatrixTab.Widgets => PermissionTargetKind.Widget,
            PermissionMatrixTab.PageTypes => PermissionTargetKind.PageType,
            _ => PermissionTargetKind.Field,
        };
        IReadOnlyList<string> permissions = columns.Select(c => c.Permission).ToList();
        var targets = (await TargetsAsync(ct)).Where(t => t.Kind == kind || (tab == PermissionMatrixTab.ContentTypes
            && t.Kind == PermissionTargetKind.Everything)).ToList();
        var listed = targets.Where(t => t.Key != null).Select(t => t.Key!).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var extra = rules.Where(r => r.TargetKind == kind && r.TargetKey != null && !listed.Contains(r.TargetKey))
            .Select(r => r.TargetKey!)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(k => k, StringComparer.OrdinalIgnoreCase);
        return targets
            .Select(t => (t.Kind, t.Key, t.DisplayName, kind == PermissionTargetKind.Field ? t.ContentType : null, permissions))
            .Concat(extra.Select(key => (kind, (string?)key, key, kind == PermissionTargetKind.Field ? key.Split('/')[0] : null, permissions)))
            .ToList();
    }

    // ─── Changes ──────────────────────────────────────────────────────────────

    public async Task<PermissionChangeResult> SetCellsAsync(
        ClaimsPrincipal actor, string roleName, PermissionRuleScope scope, IReadOnlyList<PermissionCellChange> changes,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentException.ThrowIfNullOrWhiteSpace(roleName);
        ArgumentNullException.ThrowIfNull(changes);
        var scopeId = ScopeIdOf(scope);
        var (refused, role) = await RefusalAsync(actor, roleName, scope, scopeId, ct);
        if (refused != null)
            return new PermissionChangeResult(0, [refused]);

        var evaluator = await _permissions.EvaluatorAsync(PermissionSubject.From(actor), ct);
        var existing = (await _rules.ListRoleRulesAsync(ct))
            .Where(r => SameRole(r.RoleName, role) && !HasCondition(r) && r.Scope == scope && Nullable.Equals(r.ScopeId, scopeId))
            .ToList();
        var applied = 0;
        var errors = new List<string>();
        foreach (var change in changes)
        {
            if (!CellKinds.Contains(change.Kind) || string.IsNullOrWhiteSpace(change.Permission))
            {
                errors.Add(NotACellMessage);
                continue;
            }
            var own = existing.Where(r => IsCell(r, change.Permission, change.Kind, change.Key)).ToList();
            var current = EffectOf(own);
            if (current == change.Effect && own.Count <= 1)
                continue;
            var rule = new PermissionRuleDTO
            {
                RoleName = role, Permission = change.Permission.Trim(), Effect = change.Effect ?? PermissionEffect.Allow,
                Scope = scope, ScopeId = scopeId, TargetKind = change.Kind, TargetKey = change.Key,
            };
            if (PermissionRuleService.Validate(rule) is { } invalid)
            {
                errors.Add(invalid);
                continue;
            }
            var widens = (current == PermissionEffect.Deny && change.Effect != PermissionEffect.Deny)
                || (change.Effect == PermissionEffect.Allow && current != PermissionEffect.Allow);
            if (widens && await GrantRefusalAsync(evaluator, rule, ct) is { } notHeld)
            {
                errors.Add(notHeld);
                continue;
            }
            foreach (var old in own)
                await _rules.RemoveAsync(old.Id, ct);
            if (change.Effect != null)
            {
                var (added, error) = await _rules.AddAsync(rule, ct);
                if (!added)
                {
                    errors.Add(error!);
                    continue;
                }
            }
            applied++;
        }
        return new PermissionChangeResult(applied, errors);
    }

    public async Task<(bool Success, string? ErrorMessage)> AddRuleAsync(
        ClaimsPrincipal actor, PermissionRuleDTO rule, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(rule);
        rule = rule with { ScopeId = rule.ScopeId ?? ScopeIdOf(rule.Scope) };
        if (PermissionRuleService.Validate(rule) is { } invalid)
            return (false, invalid);
        var (refused, role) = await RefusalAsync(actor, rule.RoleName, rule.Scope, rule.ScopeId, ct);
        if (refused != null)
            return (false, refused);
        rule = rule with { RoleName = role };
        if (rule.NodeId is { } node && !await _items.AllowsAsync(actor, ContentPermissions.View, node, null, ct))
            return (false, ItemNotFoundMessage);
        if (rule.Effect == PermissionEffect.Allow
            && await GrantRefusalAsync(await _permissions.EvaluatorAsync(PermissionSubject.From(actor), ct), rule, ct) is { } notHeld)
            return (false, notHeld);
        return await _rules.AddAsync(rule, ct);
    }

    public async Task<(bool Success, string? ErrorMessage, PermissionRuleDTO? Rule)> SetRuleAsync(
        ClaimsPrincipal actor, PermissionRuleDTO rule, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(rule);
        rule = rule with { ScopeId = rule.ScopeId ?? ScopeIdOf(rule.Scope) };
        if (PermissionRuleService.Validate(rule) is { } invalid)
            return (false, invalid, null);
        var (refused, role) = await RefusalAsync(actor, rule.RoleName, rule.Scope, rule.ScopeId, ct);
        if (refused != null)
            return (false, refused, null);
        rule = rule with { RoleName = role };
        if (rule.NodeId is { } node && !await _items.AllowsAsync(actor, ContentPermissions.View, node, null, ct))
            return (false, ItemNotFoundMessage, null);

        var existing = (rule.NodeId is { } item ? await _rules.ListItemRulesAsync(item, ct) : await _rules.ListRoleRulesAsync(ct))
            .FirstOrDefault(r => SaysTheSame(r, rule));
        if (existing?.Effect == rule.Effect)
            return (true, null, existing);
        // An Allow, or an Allow replacing a Deny (the same permission on the same target), needs the user to hold it.
        if (rule.Effect == PermissionEffect.Allow
            && await GrantRefusalAsync(await _permissions.EvaluatorAsync(PermissionSubject.From(actor), ct), rule, ct) is { } notHeld)
            return (false, notHeld, null);
        if (existing != null && await _rules.RemoveAsync(existing.Id, ct) is { Success: false } removed)
            return (false, removed.ErrorMessage, null);
        var stored = rule with { Id = existing?.Id ?? (rule.Id == Guid.Empty ? Guid.NewGuid() : rule.Id) };
        var (success, error) = await _rules.AddAsync(stored, ct);
        return success ? (true, null, stored) : (false, error, null);
    }

    /// <summary>
    /// Whether two rules say the same, but for their effect: one role, permission, target, scope and conditions. Both are on
    /// the same item, or both are role rules (they come from that item's list, or from the role rules).
    /// </summary>
    private static bool SaysTheSame(PermissionRuleDTO a, PermissionRuleDTO b)
        => string.Equals(a.RoleName, b.RoleName, StringComparison.OrdinalIgnoreCase)
            && string.Equals(a.Permission, b.Permission, StringComparison.OrdinalIgnoreCase)
            && a.TargetKind == b.TargetKind
            && string.Equals(a.TargetKey, b.TargetKey, StringComparison.OrdinalIgnoreCase)
            && a.Coverage == b.Coverage
            && a.Scope == b.Scope
            && Nullable.Equals(a.ScopeId, b.ScopeId)
            && a.OwnContentOnly == b.OwnContentOnly
            && string.Equals(a.Culture, b.Culture, StringComparison.OrdinalIgnoreCase)
            && string.Equals(a.Segment, b.Segment, StringComparison.Ordinal)
            && a.VersionState == b.VersionState;

    public async Task<(bool Success, string? ErrorMessage)> RemoveRuleAsync(
        ClaimsPrincipal actor, Guid ruleId, Guid? nodeId = null, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(actor);
        if (nodeId is { } node && !await _items.AllowsAsync(actor, ContentPermissions.View, node, null, ct))
            return (false, ItemNotFoundMessage);
        var rules = nodeId is { } item ? await _rules.ListItemRulesAsync(item, ct) : await _rules.ListRoleRulesAsync(ct);
        var rule = rules.FirstOrDefault(r => r.Id == ruleId);
        if (rule == null)
            return (false, RuleNotFoundMessage);
        if ((await RefusalAsync(actor, rule.RoleName, rule.Scope, rule.ScopeId, ct)).Error is { } refused)
            return (false, refused);
        if (rule.Effect == PermissionEffect.Deny
            && await GrantRefusalAsync(await _permissions.EvaluatorAsync(PermissionSubject.From(actor), ct), rule, ct) is { } notHeld)
            return (false, notHeld);
        return await _rules.RemoveAsync(ruleId, ct);
    }

    // ─── An item's grid ───────────────────────────────────────────────────────

    public async Task<ItemPermissionGrid?> GetItemGridAsync(
        ClaimsPrincipal actor, Guid nodeId, IReadOnlyList<ItemPermissionColumn> columns, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(columns);
        if (!await MayManageAsync(actor, ct) || !await _items.AllowsAsync(actor, ContentPermissions.View, nodeId, null, ct))
            return null;

        var requests = new List<PermissionRequest>();
        foreach (var column in columns)
        {
            if (await _items.RequestForAsync(column.Permission, nodeId, column.State, ct) is not { } request)
                return null;
            requests.Add(column.ChildContentType is { } childType ? NewChildOf(request, childType) : request);
        }

        var itemRules = await _rules.ListItemRulesAsync(nodeId, ct);
        var rules = (await _rules.ListRoleRulesAsync(ct)).Concat(itemRules).ToList();
        // Every request is about this item, so they name the same parents (a child's start with the item itself).
        foreach (var ancestor in requests.SelectMany(r => r.Ancestors).Where(a => a != nodeId).Distinct().ToList())
            rules.AddRange(await _rules.ListItemRulesAsync(ancestor, ct));
        var shared = new PermissionRuleSet(rules);

        var roles = (await _users.ListRolesAsync(ct)).Select(r => r.Name);
        var rows = new List<ItemPermissionRow>();
        var shown = new HashSet<Guid>();
        foreach (var role in roles.Append(PermissionHolders.SignedIn).Append(PermissionHolders.Everyone))
        {
            var holder = HolderOf(role);
            var cells = new List<PermissionMatrixCell>();
            for (var i = 0; i < columns.Count; i++)
            {
                var own = itemRules.Where(r => IsItemCell(r, role, columns[i].Permission)).ToList();
                shown.UnionWith(own.Select(r => r.Id));
                var set = own.Count == 0 ? shared : new PermissionRuleSet(rules.Except(own));
                cells.Add(new PermissionMatrixCell(columns[i].Permission, EffectOf(own),
                    set.Evaluate(holder, requests[i], TenantId, SiteId).Allowed));
            }
            rows.Add(new ItemPermissionRow(role, cells));
        }
        return new ItemPermissionGrid(columns, rows, itemRules.Count(r => !shown.Contains(r.Id)));
    }

    /// <summary>The same question about a new item of <paramref name="contentType"/> inside the item of <paramref name="request"/>.</summary>
    private static PermissionRequest NewChildOf(PermissionRequest request, string contentType)
        => request with
        {
            ContentType = contentType,
            NodeId = null,
            Ancestors = [request.NodeId!.Value, .. request.Ancestors],
            ComponentKind = null,
            ComponentKey = null,
            CreatedBy = null,
        };

    public async Task<PermissionChangeResult> SetItemCellsAsync(
        ClaimsPrincipal actor, Guid nodeId, IReadOnlyList<ItemPermissionCellChange> changes, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(changes);
        var applied = 0;
        var errors = new List<string>();
        foreach (var change in changes)
        {
            var own = await ItemCellRulesAsync(nodeId, change, ct);
            if (own.All(r => r.Effect == change.Effect) && (own.Count > 0 || change.Effect == null))
                continue;
            if (await SetItemCellAsync(actor, nodeId, change, ct) is { } error)
                errors.Add(error);
            else
                applied++;
        }
        return new PermissionChangeResult(applied, errors.Distinct().ToList());
    }

    /// <summary>Sets the cell's rule, then removes the rules that say otherwise; for Inherit, all of them. Why it failed, or null.</summary>
    private async Task<string?> SetItemCellAsync(ClaimsPrincipal actor, Guid nodeId, ItemPermissionCellChange change, CancellationToken ct)
    {
        if (change.Effect is { } effect)
        {
            var (set, error, _) = await SetRuleAsync(actor, new PermissionRuleDTO
            {
                RoleName = change.RoleName, Permission = change.Permission.Trim(), Effect = effect, Scope = PermissionRuleScope.Site,
                TargetKind = PermissionTargetKind.Item, NodeId = nodeId, Coverage = PermissionItemCoverage.ItemAndDescendants,
            }, ct);
            if (!set)
                return error;
        }
        foreach (var rule in (await ItemCellRulesAsync(nodeId, change, ct)).Where(r => r.Effect != change.Effect))
        {
            var (removed, error) = await RemoveRuleAsync(actor, rule.Id, nodeId, ct);
            if (!removed)
                return error;
        }
        return null;
    }

    private async Task<IReadOnlyList<PermissionRuleDTO>> ItemCellRulesAsync(Guid nodeId, ItemPermissionCellChange change, CancellationToken ct)
        => (await _rules.ListItemRulesAsync(nodeId, ct)).Where(r => IsItemCell(r, change.RoleName, change.Permission)).ToList();

    public async Task<PermissionCopyResult> CopyRoleAsync(
        ClaimsPrincipal actor, string sourceRole, string newRole, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceRole);
        if (!await MayManageAsync(actor, ct))
            return new PermissionCopyResult(false, NotAllowedMessage);
        if (PermissionHolders.IsReserved(sourceRole) || await StoredRoleAsync(sourceRole, ct) is not { } source)
            return new PermissionCopyResult(false, string.Format(UnknownRoleMessage, sourceRole.Trim()));
        var created = await _users.CreateRoleAsync(newRole ?? string.Empty, ActorId(actor), ct);
        if (!created.Success)
            return new PermissionCopyResult(false, created.ErrorMessage);

        var name = newRole!.Trim();
        var evaluator = await _permissions.EvaluatorAsync(PermissionSubject.From(actor), ct);
        var sources = (await _rules.ListRoleRulesAsync(ct)).Where(r => SameRole(r.RoleName, source))
            .Concat(await _rules.ListItemRulesOfRoleAsync(source, ct));
        var (copied, leftOut) = (0, 0);
        foreach (var rule in sources)
        {
            var copy = rule with { Id = Guid.Empty, RoleName = name };
            var refused = await ScopeRefusalAsync(actor, copy.Scope, copy.ScopeId, ct) != null
                || (copy.NodeId is { } node && !await _items.AllowsAsync(actor, ContentPermissions.View, node, null, ct))
                || (copy.Effect == PermissionEffect.Allow && await GrantRefusalAsync(evaluator, copy, ct) != null);
            if (refused || !(await _rules.AddAsync(copy, ct)).Success)
            {
                leftOut++;
                continue;
            }
            copied++;
        }
        return new PermissionCopyResult(true, null, copied, leftOut);
    }

    // ─── Explain ──────────────────────────────────────────────────────────────

    public async Task<PermissionExplanation> ExplainAsync(
        ClaimsPrincipal actor, PermissionExplainSubject who, PermissionRequest request, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(who);
        ArgumentNullException.ThrowIfNull(request);
        if (!await MayManageAsync(actor, ct))
            return PermissionExplanation.Failed(NotAllowedMessage);

        PermissionSubject subject;
        if (!string.IsNullOrWhiteSpace(who.RoleName))
        {
            if (!PermissionHolders.IsReserved(who.RoleName) && await StoredRoleAsync(who.RoleName, ct) == null)
                return PermissionExplanation.Failed(string.Format(UnknownRoleMessage, who.RoleName.Trim()));
            subject = HolderOf(who.RoleName);
        }
        else if (!string.IsNullOrWhiteSpace(who.UserEmail))
        {
            var email = who.UserEmail.Trim();
            if (await _users.FindIdByEmailAsync(email, ct) is not { Length: > 0 } userId)
                return PermissionExplanation.Failed(string.Format(UnknownUserMessage, email));
            var principal = Guid.TryParse(userId, out var id) ? await _principals.FindAsync(id, ct) : null;
            if (principal == null)
                return PermissionExplanation.Failed(string.Format(UserCannotSignInMessage, email));
            subject = PermissionSubject.From(principal);
        }
        else
            return PermissionExplanation.Failed(ExplainWhoMessage);

        var decision = (await _permissions.EvaluatorAsync(subject, ct)).Decide(request);
        if (decision.Rule?.NodeId is not { } ruleNode)
            return new PermissionExplanation(decision);
        var label = await _items.AllowsAsync(actor, ContentPermissions.View, ruleNode, null, ct)
            && (await _items.LabelsAsync([ruleNode], ct)).TryGetValue(ruleNode, out var found)
                ? found
                : null;
        return new PermissionExplanation(decision, label, ruleNode != request.NodeId);
    }

    // ─── Checks ───────────────────────────────────────────────────────────────

    /// <summary>
    /// Why <paramref name="actor"/> may not change a rule of <paramref name="roleName"/> at the scope (null when they may), and
    /// the role's name as stored (a reserved holder's as declared), which rules carry.
    /// </summary>
    private async Task<(string? Error, string Role)> RefusalAsync(
        ClaimsPrincipal actor, string roleName, PermissionRuleScope scope, Guid? scopeId, CancellationToken ct)
    {
        if (!await MayManageAsync(actor, ct))
            return (NotAllowedMessage, roleName);
        var role = ReservedName(roleName) ?? await StoredRoleAsync(roleName, ct);
        if (role == null)
            return (string.Format(UnknownRoleMessage, roleName.Trim()), roleName);
        return (await ScopeRefusalAsync(actor, scope, scopeId, ct), role);
    }

    private async Task<bool> MayManageAsync(ClaimsPrincipal actor, CancellationToken ct)
        => (await _permissions.CheckAsync(PermissionSubject.From(actor), new PermissionRequest(AccountsPermissions.ManageRoles), ct)).Allowed;

    private async Task<string?> ScopeRefusalAsync(ClaimsPrincipal actor, PermissionRuleScope scope, Guid? scopeId, CancellationToken ct)
        => scope switch
        {
            PermissionRuleScope.System => await _grants.IsSystemAdminAsync(actor, ct) ? null : GlobalScopeMessage,
            PermissionRuleScope.Tenant => scopeId is { } tenant && Nullable.Equals(scopeId, TenantId)
                && await _grants.IsTenantAdminAsync(actor, tenant, ct) ? null : TenantScopeMessage,
            _ => scopeId != null && Nullable.Equals(scopeId, SiteId) ? null : SiteScopeMessage,
        };

    /// <summary>
    /// Why the user of <paramref name="evaluator"/> may not grant what <paramref name="rule"/> allows (or what removing it, a
    /// Deny, would allow); null when they may.
    /// </summary>
    private async Task<string?> GrantRefusalAsync(PermissionEvaluator evaluator, PermissionRuleDTO rule, CancellationToken ct)
    {
        if (evaluator.IsUnrestricted)
            return null;
        var subject = evaluator.Subject!;
        if (PermissionHolders.IsReserved(rule.RoleName) || subject.Roles.Contains(rule.RoleName.Trim()))
            return string.Format(OwnRoleMessage, rule.RoleName.Trim());
        var permissions = rule.Permission == ContentPermissions.All
            ? _catalogue.Permissions.Select(p => p.Key).ToList()
            : [rule.Permission];
        foreach (var permission in permissions)
        {
            var templates = await TemplatesAsync(rule, permission, ct);
            if (templates.Count == 0)
                return ItemNotFoundMessage;
            foreach (var template in templates)
            {
                var request = template with
                {
                    Permission = permission,
                    Culture = rule.Culture,
                    Segment = rule.Segment,
                    State = rule.VersionState ?? template.State,
                    CreatedBy = rule.OwnContentOnly ? subject.UserId : template.CreatedBy,
                };
                if (!evaluator.Decide(request).Allowed)
                    return string.Format(NotHeldMessage, _catalogue.Find(rule.Permission)?.DisplayName ?? AllPermissionsName);
            }
        }
        return null;
    }

    /// <summary>
    /// The requests a grant of <paramref name="permission"/> by <paramref name="rule"/> must be held on: its target, and for a
    /// content action on everything, every content type, widget and page type too. None for an unknown item, which is refused.
    /// </summary>
    private async Task<IReadOnlyList<PermissionRequest>> TemplatesAsync(PermissionRuleDTO rule, string permission, CancellationToken ct)
    {
        if (rule.TargetKind == PermissionTargetKind.Item)
            return await _items.RequestForAsync(permission, rule.NodeId!.Value, rule.VersionState, ct) is { } item ? [item] : [];
        var templates = new List<PermissionRequest> { await TemplateAsync(rule.TargetKind, rule.TargetKey, ct) };
        if (rule.TargetKind == PermissionTargetKind.Everything && _catalogue.Find(permission)?.Kind == PermissionKind.ContentAction)
            foreach (var target in await TargetsAsync(ct))
                if (target.Kind is PermissionTargetKind.ContentType or PermissionTargetKind.Widget or PermissionTargetKind.PageType)
                    templates.Add(await TemplateAsync(target.Kind, target.Key, ct));
        return templates;
    }

    public async Task<PermissionRequest> RequestForAsync(
        string permission, PermissionTargetKind kind, string? key, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(permission);
        if (!CellKinds.Contains(kind) || (kind == PermissionTargetKind.Field && key?.Contains('/') != true))
            throw new ArgumentException(NotACellMessage, nameof(kind));
        return await TemplateAsync(kind, key, ct) with { Permission = permission };
    }

    /// <summary>The request on a rule target, with no permission yet.</summary>
    private async Task<PermissionRequest> TemplateAsync(PermissionTargetKind kind, string? key, CancellationToken ct)
    {
        var empty = new PermissionRequest(string.Empty);
        switch (kind)
        {
            case PermissionTargetKind.ContentType:
                return empty with { ContentType = key };
            case PermissionTargetKind.Widget or PermissionTargetKind.PageType:
                return empty with { ComponentKind = kind, ComponentKey = key };
            case PermissionTargetKind.Field:
                var slash = key!.IndexOf('/');
                var (owner, field) = (key[..slash], key[(slash + 1)..]);
                var component = (await TargetsAsync(ct)).FirstOrDefault(t =>
                    t.Kind is PermissionTargetKind.Widget or PermissionTargetKind.PageType
                    && string.Equals(t.Key, owner, StringComparison.OrdinalIgnoreCase));
                return component != null
                    ? empty with { ComponentKind = component.Kind, ComponentKey = owner, Field = field }
                    : empty with { ContentType = owner, Field = field };
            default:
                return empty;
        }
    }

    // ─── Helpers ──────────────────────────────────────────────────────────────

    private async Task<IReadOnlyList<PermissionTarget>> TargetsAsync(CancellationToken ct)
        => _targets ??= await _catalogue.GetTargetsAsync(ct);

    /// <summary>The name of the role <paramref name="roleName"/> names (any case), as stored; null when there is none.</summary>
    private async Task<string?> StoredRoleAsync(string roleName, CancellationToken ct)
        => (await _users.ListRolesAsync(ct)).FirstOrDefault(r => SameRole(r.Name, roleName))?.Name;

    private static string? ReservedName(string roleName)
        => SameRole(roleName, PermissionHolders.Everyone) ? PermissionHolders.Everyone
            : SameRole(roleName, PermissionHolders.SignedIn) ? PermissionHolders.SignedIn
            : null;

    private Guid? ScopeIdOf(PermissionRuleScope scope) => scope switch
    {
        PermissionRuleScope.System => null,
        PermissionRuleScope.Tenant => TenantId,
        _ => SiteId,
    };

    /// <summary>Whether a rule applies on this site: a system rule, this tenant's or this site's.</summary>
    private bool AppliesHere(PermissionRuleDTO rule) => rule.Scope switch
    {
        PermissionRuleScope.System => true,
        PermissionRuleScope.Tenant => TenantId != null && Nullable.Equals(rule.ScopeId, TenantId),
        _ => SiteId != null && Nullable.Equals(rule.ScopeId, SiteId),
    };

    private static string ActorId(ClaimsPrincipal actor) => actor.FindFirstValue(ClaimTypes.NameIdentifier) ?? string.Empty;

    private static bool SameRole(string a, string b) => string.Equals(a.Trim(), b.Trim(), StringComparison.OrdinalIgnoreCase);

    private static bool HasCondition(PermissionRuleDTO rule)
        => rule.OwnContentOnly || rule.Culture != null || rule.Segment != null || rule.VersionState != null;

    private static bool IsCell(PermissionRuleDTO rule, string permission, PermissionTargetKind kind, string? key)
        => rule.TargetKind == kind
            && string.Equals(rule.Permission, permission.Trim(), StringComparison.OrdinalIgnoreCase)
            && string.Equals(rule.TargetKey, key, StringComparison.OrdinalIgnoreCase);

    /// <summary>Whether an item's rule is a cell of its grid: the current site's, unconditional, on the item and everything inside it.</summary>
    private bool IsItemCell(PermissionRuleDTO rule, string roleName, string permission)
        => rule.Scope == PermissionRuleScope.Site
            && Nullable.Equals(rule.ScopeId, SiteId)
            && rule.Coverage == PermissionItemCoverage.ItemAndDescendants
            && !HasCondition(rule)
            && SameRole(rule.RoleName, roleName)
            && string.Equals(rule.Permission, permission.Trim(), StringComparison.OrdinalIgnoreCase);

    /// <summary>The cell's effect: Deny when any of its rules denies (as on a tie), else Allow, else null (no rule).</summary>
    private static PermissionEffect? EffectOf(IReadOnlyList<PermissionRuleDTO> rules)
        => rules.Any(r => r.Effect == PermissionEffect.Deny) ? PermissionEffect.Deny
            : rules.Count > 0 ? PermissionEffect.Allow : null;

    /// <summary>Someone who holds only <paramref name="roleName"/>: a member of the role, a signed-in user, or anyone.</summary>
    private static PermissionSubject HolderOf(string roleName)
    {
        var name = roleName.Trim();
        if (string.Equals(name, PermissionHolders.Everyone, StringComparison.OrdinalIgnoreCase))
            return PermissionSubject.Anonymous;
        var roles = string.Equals(name, PermissionHolders.SignedIn, StringComparison.OrdinalIgnoreCase)
            ? new HashSet<string>()
            : new HashSet<string>(StringComparer.OrdinalIgnoreCase) { name };
        return new PermissionSubject(null, roles, true, false);
    }
}
