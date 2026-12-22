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
    private readonly ICmsCacheGeneration? _generation;

    // The rules built last, and the tenant and generation they were read at: every check of a request reuses them (a read
    // from the data cache deserializes every rule). A rule change moves the generation, so it applies at once.
    private (string Key, PermissionRuleSet Rules)? _built;

    /// <param name="tenants">The current tenant; null on a host built without the CMS's database services (no tenant rules).</param>
    /// <param name="generation">The cache generation the built rules are kept for; null builds them on every check.</param>
    public PermissionService(
        CmsDbContext context, IContentReadCache cache, IContentActorContext actors, ISiteContext sites, ITenantContext? tenants = null,
        ICmsCacheGeneration? generation = null)
    {
        _generation = generation;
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
        return await EvaluatorAsync(PermissionSubject.From(actor.Principal), ct);
    }

    public async Task<PermissionEvaluator> EvaluatorAsync(PermissionSubject subject, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(subject);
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
        if (_context.HasOpenTransaction)
            return new PermissionRuleSet(await LoadAsync(ct));

        var tenant = _tenants?.TenantId;
        var key = _generation == null ? null : $"{tenant}:{_generation.KeyFor(tenant)}";
        if (key != null && _built is { } built && built.Key == key)
            return built.Rules;
        var rules = new PermissionRuleSet(await _cache.GetOrCreateAsync(CacheKey, async token => await LoadAsync(token), ct));
        if (key != null)
            _built = (key, rules);
        return rules;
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
