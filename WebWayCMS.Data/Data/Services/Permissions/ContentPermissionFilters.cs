using System.Linq.Expressions;

using Microsoft.EntityFrameworkCore;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Lifecycle;
using WebWayCMS.Data.Services.Variants;

namespace WebWayCMS.Data.Services.Permissions;

/// <summary>
/// Builds each content type's filter once per request (scoped). Every state and creator is decided from the type's rules;
/// the items an item rule may decide (the rule's item, or its descendants) are decided one by one, with their real
/// parents, creator and state.
/// </summary>
public sealed class ContentPermissionFilters : IContentPermissionFilters
{
    private readonly CmsDbContext _context;
    private readonly IPermissionService _permissions;
    private readonly IContentAncestry _ancestry;
    private readonly IContentVariantScope _variants;
    private readonly Dictionary<(string ContentType, string Permission, ContentVariant Variant), ContentPermissionFilter> _built = [];
    private int _depth;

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
        return new Scope(this);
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

        var rules = evaluator.Rules.ItemRulesFor(subject, permission);
        if (rules.Count == 0)
            return new ContentPermissionFilter(false, grants, userId, [], []);

        var parents = rules.Where(r => r.Coverage != PermissionItemCoverage.Item).Select(r => r.NodeId.GetValueOrDefault()).Distinct().ToList();
        var touched = rules.Where(r => r.Coverage != PermissionItemCoverage.Descendants).Select(r => r.NodeId.GetValueOrDefault())
            .Concat(await _ancestry.DescendantsAsync(parents, ct))
            .Distinct()
            .ToList();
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
            }).Allowed)
            .Select(f => f.Key)
            .ToList();
        return new ContentPermissionFilter(false, grants, userId, allowed, facts.Keys.ToList());
    }

    /// <summary>Ends one <see cref="Use"/>, once.</summary>
    private sealed class Scope(ContentPermissionFilters owner) : IDisposable
    {
        private bool _disposed;

        public void Dispose()
        {
            if (_disposed)
                return;
            _disposed = true;
            owner._depth--;
        }
    }
}
