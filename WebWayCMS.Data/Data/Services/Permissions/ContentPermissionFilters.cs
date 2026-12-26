using System.Linq.Expressions;

using Microsoft.EntityFrameworkCore;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Lifecycle;
using WebWayCMS.Data.Services.Variants;

namespace WebWayCMS.Data.Services.Permissions;

/// <summary>
/// Builds each content type's filter once per request (scoped). Every state and creator is decided from the type's rules;
/// the items an item rule may decide (the rule's item, or its descendants), and those whose widget or page type has a rule,
/// are decided one by one, with their real parents, creator, state and component.
/// </summary>
public sealed class ContentPermissionFilters : IContentPermissionFilters
{
    private readonly CmsDbContext _context;
    private readonly IPermissionService _permissions;
    private readonly IContentAncestry _ancestry;
    private readonly IContentVariantScope _variants;
    private readonly Dictionary<(string ContentType, string Permission, ContentVariant Variant), ContentPermissionFilter> _built = [];

    // The items each subject's item rules for a permission touch (their nodes and the descendants they cover), the same for
    // every type. Keyed by the subject too: the public site also asks as an anonymous visitor.
    private readonly Dictionary<string, IReadOnlySet<Guid>> _touched = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<Guid> _refused = [];
    private int _depth;
    private int _publicDepth;

    public ContentPermissionFilters(
        CmsDbContext context, IPermissionService permissions, IContentAncestry ancestry, IContentVariantScope variants)
    {
        _context = context ?? throw new ArgumentNullException(nameof(context));
        _permissions = permissions ?? throw new ArgumentNullException(nameof(permissions));
        _ancestry = ancestry ?? throw new ArgumentNullException(nameof(ancestry));
        _variants = variants ?? throw new ArgumentNullException(nameof(variants));
    }

    public bool IsActive => _depth > 0;

    public IDisposable Use()
    {
        _depth++;
        return new Scope(() => _depth--);
    }

    public bool IsPublic => _publicDepth > 0;

    public IDisposable UsePublic()
    {
        _publicDepth++;
        return new Scope(() => _publicDepth--);
    }

    public bool WasRefused(Guid nodeId) => _refused.Contains(nodeId);

    public async Task<List<T>> VisibleAsync<T>(string contentType, IReadOnlyList<T> items, CancellationToken ct = default)
        where T : IVersionedContent
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(contentType);
        ArgumentNullException.ThrowIfNull(items);
        if (!(IsPublic || IsActive) || ContentLifecycle.IsRunning || items.Count == 0)
            return items.ToList();
        var evaluator = await _permissions.EvaluatorAsync(ct);
        if (evaluator.IsUnrestricted)
            return items.ToList();
        var visible = await DecideAsync(evaluator, contentType, items, ct);
        var kept = visible.Cast<object>().ToHashSet(ReferenceEqualityComparer.Instance);
        foreach (var item in items.Where(i => !kept.Contains(i)))
            _refused.Add(item.Version.NodeId);
        return visible;
    }

    public async Task<bool> AnyVisibleToEveryoneAsync<T>(string contentType, IReadOnlyList<T> items, CancellationToken ct = default)
        where T : IVersionedContent
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(contentType);
        ArgumentNullException.ThrowIfNull(items);
        if (items.Count == 0)
            return false;
        var evaluator = await _permissions.EvaluatorAsync(PermissionSubject.Anonymous, ct);
        return (await DecideAsync(evaluator, contentType, items, ct)).Count > 0;
    }

    /// <summary>The <paramref name="items"/> <paramref name="evaluator"/>'s subject may view, in order.</summary>
    private async Task<List<T>> DecideAsync<T>(PermissionEvaluator evaluator, string contentType, IReadOnlyList<T> items, CancellationToken ct)
        where T : IVersionedContent
    {
        var subject = evaluator.Subject!;
        var ids = items.Select(i => i.Version.NodeId).Distinct().ToList();
        // Only an item an item rule may decide (the rule's item, or below one) needs its parents; the rest are decided by
        // the type, component and role rules alone.
        var touched = await TouchedAsync(evaluator.Rules, subject, ContentPermissions.View, ct);
        var described = ids.Where(touched.Contains).ToList();
        var facts = described.Count == 0
            ? new Dictionary<Guid, ContentItemFacts>()
            : await _ancestry.DescribeManyAsync(described, _variants.Current, ct);
        var creators = subject.UserId == null
            ? new Dictionary<Guid, Guid?>()
            : await _context.Set<ContentNode>().AsNoTracking()
                .Where(n => ids.Contains(n.Id))
                .Select(n => new { n.Id, n.CreatedBy })
                .ToDictionaryAsync(n => n.Id, n => n.CreatedBy, ct);

        var visible = new List<T>();
        foreach (var item in items)
        {
            var nodeId = item.Version.NodeId;
            var fact = facts.GetValueOrDefault(nodeId);
            var request = new PermissionRequest(ContentPermissions.View)
            {
                ContentType = contentType,
                NodeId = nodeId,
                Ancestors = fact?.Ancestors ?? [],
                CreatedBy = fact?.CreatedBy ?? creators.GetValueOrDefault(nodeId)?.ToString(),
                State = item.Version.State,
                Culture = item.Version.Culture,
                Segment = item.Version.Segment,
            };
            if (item is IComponentContent component)
                request = request with { ComponentKind = component.ComponentKind, ComponentKey = component.ComponentKey };
            if (evaluator.Decide(request).Allowed)
                visible.Add(item);
        }
        return visible;
    }

    public async Task<ContentPermissionFilter> ForReadsAsync(string contentType, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(contentType);
        return !IsActive || ContentLifecycle.IsRunning
            ? ContentPermissionFilter.All
            : await ForAsync(contentType, ContentPermissions.View, ct);
    }

    public async Task<ContentPermissionFilter> ForAsync(string contentType, string permission, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(contentType);
        ArgumentException.ThrowIfNullOrWhiteSpace(permission);
        var evaluator = await _permissions.EvaluatorAsync(ct);
        if (evaluator.IsUnrestricted)
            return ContentPermissionFilter.All;

        var variant = _variants.Current;
        var key = (contentType, permission, variant);
        if (!_built.TryGetValue(key, out var filter))
            _built[key] = filter = await BuildAsync(evaluator, evaluator.Subject!, contentType, permission, variant, ct);
        return filter;
    }

    public async Task<bool> AllowsAsync(string contentType, string permission, Guid nodeId, CancellationToken ct = default)
    {
        var filter = await ForAsync(contentType, permission, ct);
        return filter.AllowsWithoutFacts(nodeId) ?? (await AllowedAsync(permission, [nodeId], ct)).Contains(nodeId);
    }

    public async Task<IReadOnlySet<Guid>> AllowedAsync(string permission, IReadOnlyCollection<Guid> nodeIds, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(permission);
        ArgumentNullException.ThrowIfNull(nodeIds);
        var ids = nodeIds.Distinct().ToList();
        var variant = _variants.Current;
        var nodes = await _context.Set<ContentNode>().AsNoTracking()
            .Where(n => ids.Contains(n.Id))
            .Select(n => new
            {
                n.Id,
                n.ContentTypeKey,
                n.CreatedBy,
                States = n.Versions
                    .Where(v => v.IsCurrentDraft
                        && ((v.Culture == variant.Culture && v.Segment == variant.Segment) || (v.Culture == "" && v.Segment == "")))
                    .Select(v => new { v.State, IsVariant = v.Culture == variant.Culture && v.Segment == variant.Segment })
                    .ToList(),
            })
            .ToListAsync(ct);

        var allowed = new HashSet<Guid>();
        foreach (var node in nodes.Where(n => n.ContentTypeKey.Length > 0))
        {
            var filter = await ForAsync(node.ContentTypeKey, permission, ct);
            var state = node.States.OrderByDescending(s => s.IsVariant).Select(s => (ContentVersionState?)s.State).FirstOrDefault();
            if (state is { } current && filter.Allows(node.Id, current, node.CreatedBy))
                allowed.Add(node.Id);
        }
        return allowed;
    }

    public async Task<Expression<Func<ContentVersion, bool>>?> ReadPredicateAsync(
        IReadOnlyCollection<string> contentTypes, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(contentTypes);
        var filters = new List<(string ContentType, ContentPermissionFilter Filter)>();
        foreach (var contentType in contentTypes.Where(k => !string.IsNullOrWhiteSpace(k)).Select(k => k.ToLowerInvariant()).Distinct())
            filters.Add((contentType, await ForReadsAsync(contentType, ct)));
        if (filters.All(f => f.Filter.AllowsAll))
            return null;
        return filters
            .Select(f => f.Filter.OfType(f.ContentType))
            .Aggregate((Expression<Func<ContentVersion, bool>>)(v => false), ContentPermissionFilter.Or);
    }

    private async Task<ContentPermissionFilter> BuildAsync(
        PermissionEvaluator evaluator, PermissionSubject subject, string contentType, string permission, ContentVariant variant,
        CancellationToken ct)
    {
        PermissionRequest Ask() => new(permission)
        {
            ContentType = contentType,
            Culture = variant.Culture,
            Segment = variant.Segment,
        };

        var userId = Guid.TryParse(subject.UserId, out var id) ? id : (Guid?)null;
        var grants = new List<ContentPermissionGrant>();
        foreach (var state in Enum.GetValues<ContentVersionState>())
        {
            var own = userId != null && evaluator.Decide(Ask() with { State = state, CreatedBy = subject.UserId }).Allowed;
            var others = evaluator.Decide(Ask() with { State = state }).Allowed;
            if (own || others)
                grants.Add(new ContentPermissionGrant(state, own == others ? null : own));
        }

        // An item of a component with a rule is decided one by one too: its row does not tell the database which rule wins.
        var components = ContentComponents.KindOf(contentType) is { } kind
            ? evaluator.Rules.ComponentsWithRules(subject, permission, kind)
            : [];
        var touched = (await TouchedAsync(evaluator.Rules, subject, permission, ct)).ToHashSet();
        if (components.Count > 0)
            touched.UnionWith(await ContentComponents.NodesOfAsync(_context, contentType, components, ct));
        if (touched.Count == 0)
            return new ContentPermissionFilter(false, grants, userId, [], []);

        var ofType = await _context.Set<ContentNode>().AsNoTracking()
            .Where(n => touched.Contains(n.Id) && n.ContentTypeKey == contentType)
            .Select(n => n.Id)
            .ToListAsync(ct);
        var facts = await _ancestry.DescribeManyAsync(ofType, variant, ct);
        var allowed = facts
            .Where(f => evaluator.Decide(Ask() with
            {
                NodeId = f.Key,
                Ancestors = f.Value.Ancestors,
                CreatedBy = f.Value.CreatedBy,
                State = f.Value.State,
                ComponentKind = f.Value.ComponentKind,
                ComponentKey = f.Value.ComponentKey,
            }).Allowed)
            .Select(f => f.Key)
            .ToList();
        return new ContentPermissionFilter(false, grants, userId, allowed.ToHashSet(), facts.Keys.ToHashSet());
    }

    /// <summary>
    /// The items <paramref name="subject"/>'s item rules for <paramref name="permission"/> touch: their nodes and the descendants
    /// they cover, read once per request.
    /// </summary>
    private async Task<IReadOnlySet<Guid>> TouchedAsync(PermissionRuleSet ruleSet, PermissionSubject subject, string permission, CancellationToken ct)
    {
        var key = $"{permission}|{subject.UserId}|{subject.IsSignedIn}|{string.Join(",", subject.Roles.Order(StringComparer.OrdinalIgnoreCase))}";
        if (_touched.TryGetValue(key, out var touched))
            return touched;
        var rules = ruleSet.ItemRulesFor(subject, permission);
        var parents = rules.Where(r => r.Coverage != PermissionItemCoverage.Item).Select(r => r.NodeId.GetValueOrDefault()).Distinct().ToList();
        return _touched[key] = rules.Where(r => r.Coverage != PermissionItemCoverage.Descendants).Select(r => r.NodeId.GetValueOrDefault())
            .Concat(await _ancestry.DescendantsAsync(parents, ct))
            .ToHashSet();
    }

    /// <summary>Ends one <see cref="Use"/> or <see cref="UsePublic"/>, once.</summary>
    private sealed class Scope(Action end) : IDisposable
    {
        private bool _disposed;

        public void Dispose()
        {
            if (_disposed)
                return;
            _disposed = true;
            end();
        }
    }
}
