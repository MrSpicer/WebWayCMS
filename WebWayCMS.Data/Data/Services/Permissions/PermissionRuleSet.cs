using WebWayCMS.Data.Models;

namespace WebWayCMS.Data.Services.Permissions;

/// <summary>
/// The rules of one tenant, and the decision they give. The most specific target decides: the field, then the item, then
/// its parents nearest first, then the content type or component, then everything. On that target a site rule beats a
/// tenant rule, which beats a system rule; then a real role beats Signed-in users, which beat Everyone; then Deny beats
/// Allow. A rule for <c>*</c> counts as a rule for each permission. A rule whose condition doesn't match is ignored.
/// With no rule, published content may be viewed and everything else is denied. A permission outside the subject's limit (a
/// limited API token's) is denied before any of that.
/// </summary>
public sealed class PermissionRuleSet
{
    private readonly List<PermissionRuleDTO> _roleRules;
    private readonly ILookup<Guid, PermissionRuleDTO> _itemRules;

    public PermissionRuleSet(IEnumerable<PermissionRuleDTO> rules)
    {
        ArgumentNullException.ThrowIfNull(rules);
        var all = rules.OrderBy(r => r.CreatedUtc).ThenBy(r => r.Id).ToList();
        _roleRules = all.Where(r => r.NodeId == null).ToList();
        _itemRules = all.Where(r => r.NodeId != null).ToLookup(r => r.NodeId!.Value);
        Count = all.Count;
    }

    /// <summary>An empty set: only the defaults apply.</summary>
    public static PermissionRuleSet Empty { get; } = new([]);

    /// <summary>How many rules the set holds.</summary>
    public int Count { get; }

    /// <summary>The decision for <paramref name="subject"/> on the site <paramref name="siteId"/> of <paramref name="tenantId"/>.</summary>
    public PermissionDecision Evaluate(PermissionSubject subject, PermissionRequest request, Guid? tenantId, Guid? siteId)
    {
        ArgumentNullException.ThrowIfNull(subject);
        ArgumentNullException.ThrowIfNull(request);
        if (!subject.Permits(request.Permission))
            return new PermissionDecision(false, PermissionDecisionReason.TokenLimit);
        if (subject.IsSystemAdmin)
            return new PermissionDecision(true, PermissionDecisionReason.SystemAdmin);

        foreach (var level in Levels(request))
        {
            var candidates = level
                .Where(r => Applies(r, subject, request, tenantId, siteId))
                .ToList();
            if (candidates.Count == 0)
                continue;
            var scope = candidates.Max(r => r.Scope);
            var holder = candidates.Where(r => r.Scope == scope).Max(r => HolderRank(r, subject));
            var tied = candidates.Where(r => r.Scope == scope && HolderRank(r, subject) == holder).ToList();
            var decider = tied.FirstOrDefault(r => r.Effect == PermissionEffect.Deny) ?? tied[0];
            return new PermissionDecision(decider.Effect == PermissionEffect.Allow, PermissionDecisionReason.Rule, decider);
        }

        return request.Permission == ContentPermissions.View && request.State == ContentVersionState.Published
            ? new PermissionDecision(true, PermissionDecisionReason.PublishedIsPublic)
            : new PermissionDecision(false, PermissionDecisionReason.NoRule);
    }

    /// <summary>
    /// The item rules that could apply to <paramref name="subject"/> for <paramref name="permission"/>: theirs, for it or
    /// for <c>*</c>. Their scope and conditions are not checked; <see cref="Evaluate"/> does that per item.
    /// </summary>
    public IReadOnlyList<PermissionRuleDTO> ItemRulesFor(PermissionSubject subject, string permission)
    {
        ArgumentNullException.ThrowIfNull(subject);
        return _itemRules.SelectMany(g => g).Where(r => IsFor(r, subject, permission)).ToList();
    }

    /// <summary>
    /// The widgets or page types (<paramref name="kind"/>) with a rule that could apply to <paramref name="subject"/> for
    /// <paramref name="permission"/>, as <see cref="ItemRulesFor"/> gives the items.
    /// </summary>
    public IReadOnlyList<string> ComponentsWithRules(PermissionSubject subject, string permission, PermissionTargetKind kind)
    {
        ArgumentNullException.ThrowIfNull(subject);
        return _roleRules.Where(r => r.TargetKind == kind && IsFor(r, subject, permission))
            .Select(r => r.TargetKey ?? string.Empty)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static bool IsFor(PermissionRuleDTO rule, PermissionSubject subject, string permission)
        => (rule.Permission == ContentPermissions.All || string.Equals(rule.Permission, permission, StringComparison.OrdinalIgnoreCase))
            && HolderRank(rule, subject) >= 0;

    /// <summary>The rules of each target, from the most specific to everything.</summary>
    private IEnumerable<IEnumerable<PermissionRuleDTO>> Levels(PermissionRequest request)
    {
        // A component's setting is keyed by the component ({widget}/{setting}), a form field by its type.
        var owner = request.ComponentKind != null ? request.ComponentKey : request.ContentType;
        if (request.Field != null && owner != null)
        {
            var key = $"{owner}/{request.Field}";
            yield return _roleRules.Where(r => r.TargetKind == PermissionTargetKind.Field
                && string.Equals(r.TargetKey, key, StringComparison.OrdinalIgnoreCase));
        }
        if (request.NodeId is { } node)
            yield return _itemRules[node].Where(r => r.Coverage != PermissionItemCoverage.Descendants);
        foreach (var ancestor in request.Ancestors)
            yield return _itemRules[ancestor].Where(r => r.Coverage != PermissionItemCoverage.Item);
        yield return _roleRules.Where(r =>
            (r.TargetKind == PermissionTargetKind.ContentType && request.ContentType != null
                && string.Equals(r.TargetKey, request.ContentType, StringComparison.OrdinalIgnoreCase))
            || (request.ComponentKind is { } kind && r.TargetKind == kind
                && string.Equals(r.TargetKey, request.ComponentKey, StringComparison.OrdinalIgnoreCase)));
        yield return _roleRules.Where(r => r.TargetKind == PermissionTargetKind.Everything);
    }

    private static bool Applies(PermissionRuleDTO rule, PermissionSubject subject, PermissionRequest request, Guid? tenantId, Guid? siteId)
        => IsFor(rule, subject, request.Permission)
            && rule.Scope switch
            {
                PermissionRuleScope.System => true,
                PermissionRuleScope.Tenant => tenantId != null && Nullable.Equals(rule.ScopeId, tenantId),
                _ => siteId != null && Nullable.Equals(rule.ScopeId, siteId),
            }
            && (!rule.OwnContentOnly || (subject.UserId != null && string.Equals(subject.UserId, request.CreatedBy, StringComparison.OrdinalIgnoreCase)))
            && (rule.Culture == null || string.Equals(rule.Culture, request.Culture ?? string.Empty, StringComparison.OrdinalIgnoreCase))
            && (rule.Segment == null || string.Equals(rule.Segment, request.Segment ?? string.Empty, StringComparison.Ordinal))
            && (rule.VersionState == null || rule.VersionState == request.State);

    /// <summary>2 for one of the subject's roles, 1 for Signed-in users, 0 for Everyone, -1 when the rule is not theirs.</summary>
    private static int HolderRank(PermissionRuleDTO rule, PermissionSubject subject)
    {
        if (string.Equals(rule.RoleName, PermissionHolders.Everyone, StringComparison.OrdinalIgnoreCase))
            return 0;
        if (string.Equals(rule.RoleName, PermissionHolders.SignedIn, StringComparison.OrdinalIgnoreCase))
            return subject.IsSignedIn ? 1 : -1;
        return subject.Roles.Contains(rule.RoleName) ? 2 : -1;
    }
}
