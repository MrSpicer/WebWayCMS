using Microsoft.EntityFrameworkCore;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Caching;
using WebWayCMS.Data.Services.Lifecycle;
using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Data.Services.Tenancy;

namespace WebWayCMS.Data.Services.Permissions;

/// <inheritdoc />
public sealed class PermissionService : IPermissionService
{
    /// <summary>The data cache key of the current tenant's rules (the cache adds the tenant and its generation).</summary>
    public const string CacheKey = "permissions:rules";

    private readonly CmsDbContext _context;
    private readonly IContentReadCache _cache;
    private readonly IContentActorContext _actors;
    private readonly ISiteContext _sites;
    private readonly ITenantContext? _tenants;

    /// <param name="tenants">The current tenant; null on a host built without the CMS's database services (no tenant rules).</param>
    public PermissionService(
        CmsDbContext context, IContentReadCache cache, IContentActorContext actors, ISiteContext sites, ITenantContext? tenants = null)
    {
        _context = context ?? throw new ArgumentNullException(nameof(context));
        _cache = cache ?? throw new ArgumentNullException(nameof(cache));
        _actors = actors ?? throw new ArgumentNullException(nameof(actors));
        _sites = sites ?? throw new ArgumentNullException(nameof(sites));
        _tenants = tenants;
    }

    public async Task<PermissionDecision> CheckAsync(PermissionRequest request, CancellationToken ct = default)
        => (await CheckManyAsync([request ?? throw new ArgumentNullException(nameof(request))], ct))[0];

    public async Task<PermissionDecision> CheckAsync(PermissionSubject subject, PermissionRequest request, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(subject);
        ArgumentNullException.ThrowIfNull(request);
        var rules = await RulesAsync(ct);
        return rules.Evaluate(subject, request, _tenants?.TenantId, SiteId());
    }

    public async Task<IReadOnlyList<PermissionDecision>> CheckManyAsync(IReadOnlyList<PermissionRequest> requests, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(requests);
        if (requests.Count == 0)
            return [];
        var evaluator = await EvaluatorAsync(ct);
        return requests.Select(evaluator.Decide).ToList();
    }

    public async Task<PermissionEvaluator> EvaluatorAsync(CancellationToken ct = default)
    {
        var actor = _actors.Current;
        if (actor.IsSystem)
            return new PermissionEvaluator(null, PermissionRuleSet.Empty, null, null);
        var subject = PermissionSubject.From(actor.Principal);
        return subject.IsSystemAdmin
            ? new PermissionEvaluator(subject, PermissionRuleSet.Empty, null, null)
            : new PermissionEvaluator(subject, await RulesAsync(ct), _tenants?.TenantId, SiteId());
    }

    public async Task<bool> IsAllowedAsync(string permission, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(permission);
        return (await CheckAsync(new PermissionRequest(permission), ct)).Allowed;
    }

    /// <summary>The tenant's rules, through the data cache unless a transaction is open (it may hold an unsaved rule).</summary>
    private async Task<PermissionRuleSet> RulesAsync(CancellationToken ct)
    {
        var rows = _context.HasOpenTransaction
            ? await LoadAsync(ct)
            : await _cache.GetOrCreateAsync(CacheKey, async token => await LoadAsync(token), ct);
        return new PermissionRuleSet(rows);
    }

    private Task<List<PermissionRuleDTO>> LoadAsync(CancellationToken ct)
        => _context.Set<PermissionRuleDTO>().AsNoTracking().ToListAsync(ct);

    private Guid? SiteId()
    {
        try
        {
            return _sites.SiteId;
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }
}
