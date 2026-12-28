using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.OutputCaching;
using Microsoft.AspNetCore.StaticAssets;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Primitives;

using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.Caching;
using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Data.Services.Variants;

namespace WebWayCMS.Caching;

/// <summary>
/// The one output cache policy: anonymous 200 GET/HEAD responses on public paths, stored for
/// <see cref="CacheOptions.OutputCacheExpiration"/>. The cache key carries the cross-host
/// generation stamp (<c>VaryByValues["gen"]</c>), so a publish on any host moves the key and the
/// old responses stop matching; <see cref="CmsCacheInvalidation"/> additionally evicts the
/// <see cref="Tag"/> locally on every bump.
/// Excluded paths never enter the cache: the admin area (<c>/wadmin</c>, segment boundary, like
/// Presentation's <c>AdminPathPrefix</c>), the draft preview (<c>/_preview</c>), <c>/api</c> (per-user JSON), the
/// paths modules add (<see cref="UncachedPathOptions"/>: Identity, media, the MCP endpoint), <c>/_content</c> (package static assets), <c>/.well-known</c> (discovery), and the
/// health endpoints (<see cref="CmsHealthCheckOptions"/>: a readiness answer must always be live). A response is
/// stored only if it is not a static asset (an endpoint carrying a <see cref="StaticAssetDescriptor"/>: fingerprinted,
/// browser-cached as immutable, and served precompressed from disk), it is 200, sets no <c>Set-Cookie</c>, is not marked <c>no-store</c>/<c>private</c>, was not
/// turned into a draft or snapshot read while it rendered (the route transformer marks those
/// after <see cref="CacheRequestAsync"/> ran), and the generation did not move meanwhile.
/// </summary>
public sealed class CmsPublicOutputCachePolicy : IOutputCachePolicy
{
    /// <summary>The tag every stored public response carries, evicted on a generation bump.</summary>
    public const string Tag = "cms-public";

    internal const string GenerationItemKey = "CmsCache:Generation";
    private const string AdminPrefix = "/wadmin";

    private readonly ICmsCacheGeneration _generation;
    private readonly CacheOptions _options;
    private readonly ISet<string> _uncachedPaths;
    private readonly CmsHealthCheckOptions _healthOptions;
    private readonly ISiteContext? _siteContext;
    private readonly ISiteRegistry? _sites;
    private readonly OutputCacheVaryOptions _vary;

    public CmsPublicOutputCachePolicy(
        ICmsCacheGeneration generation,
        IOptions<CacheOptions> options,
        IOptions<UncachedPathOptions> uncachedPaths,
        IOptions<CmsHealthCheckOptions>? healthOptions = null,
        ISiteContext? siteContext = null,
        ISiteRegistry? sites = null,
        IOptions<OutputCacheVaryOptions>? vary = null)
    {
        _generation = generation ?? throw new ArgumentNullException(nameof(generation));
        _options = options?.Value ?? throw new ArgumentNullException(nameof(options));
        _uncachedPaths = uncachedPaths?.Value.Paths ?? throw new ArgumentNullException(nameof(uncachedPaths));
        _healthOptions = healthOptions?.Value ?? new CmsHealthCheckOptions();
        _siteContext = siteContext;
        _sites = sites;
        _vary = vary?.Value ?? new OutputCacheVaryOptions();
    }

    public ValueTask CacheRequestAsync(OutputCacheContext context, CancellationToken cancellationToken = default)
    {
        var request = context.HttpContext.Request;
        // A per-visitor resolver (an experiment assignment) can turn caching off; the chain key varies the
        // stored response so one variant's page is never served for another's.
        var resolver = context.HttpContext.RequestServices.GetService<IContentVariantResolver>();
        var cacheable = (request.Method == HttpMethods.Get || request.Method == HttpMethods.Head)
            && !context.HttpContext.User.Identity!.IsAuthenticated
            && !request.Headers.ContainsKey("Authorization")
            && !IsExcludedPath(request.Path)
            && resolver?.IsCacheable != false;
        context.EnableOutputCaching = cacheable;
        // The middleware decides lookup and body capture right after this call: without both flags a
        // response is neither served from the cache nor buffered for storing (ServeResponseAsync can
        // still veto the store, it cannot start a capture).
        context.AllowCacheLookup = cacheable;
        context.AllowCacheStorage = cacheable;
        if (cacheable)
        {
            var tenant = Tenant();
            var generation = _generation.KeyFor(tenant);
            context.HttpContext.Items[GenerationItemKey] = generation;
            context.CacheVaryByRules.VaryByValues["gen"] = generation;
            context.CacheVaryByRules.VaryByValues["variant"] =
                (resolver?.Resolve() ?? ContentVariantChain.Default).Key;
            // The key varies by host name (VaryByHost, on by default), which already separates the sites; their ids
            // are the backstop, e.g. for a host name that moves to another site.
            context.CacheVaryByRules.VaryByHost = true;
            context.CacheVaryByRules.VaryByValues["site"] =
                SiteResolution.Of(context.HttpContext)?.SiteId?.ToString() ?? string.Empty;
            // The catch-all route puts the page path in the query-less slug, but admin pages pass
            // ?role= and friends: vary on the whole query string.
            context.CacheVaryByRules.QueryKeys = "*";
            foreach (var (_, headers) in _vary.HeadersByPath.Where(v => OnSegment(request.Path, v.Key)))
                context.CacheVaryByRules.HeaderNames = StringValues.Concat(
                    context.CacheVaryByRules.HeaderNames, headers.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries));
            context.Tags.Add(tenant is null ? Tag : $"{Tag}:{tenant}");
            context.ResponseExpirationTimeSpan = _options.OutputCacheExpiration;
        }
        return default;
    }

    public ValueTask ServeFromCacheAsync(OutputCacheContext context, CancellationToken cancellationToken = default)
    {
        context.AllowCacheLookup = context.EnableOutputCaching;
        return default;
    }

    public ValueTask ServeResponseAsync(OutputCacheContext context, CancellationToken cancellationToken = default)
    {
        var httpContext = context.HttpContext;
        var items = httpContext.Items!;
        var cacheable = context.EnableOutputCaching
            && httpContext.GetEndpoint()?.Metadata.GetMetadata<StaticAssetDescriptor>() is null
            && httpContext.Response.StatusCode == StatusCodes.Status200OK
            && !httpContext.Response.Headers.ContainsKey("Set-Cookie")
            && !HasNoStoreOrPrivate(httpContext.Response.Headers["Cache-Control"].ToString())
            && items.TryGetValue(GenerationItemKey, out var stored)
            && stored is string generation
            && _generation.KeyFor(Tenant()) == generation
            && items[PreviewConstants.DraftRequestItemKey] is not true
            && items[PreviewConstants.SnapshotRequestItemKey] is not ContentReadSnapshot;
        context.AllowCacheStorage = cacheable;
        return default;
    }

    private Guid? Tenant()
    {
        if (_siteContext == null || _sites == null)
            return null;
        Guid? site;
        try
        {
            site = _siteContext.SiteId;
        }
        catch (InvalidOperationException)
        {
            return null;
        }
        var tenant = site is { } id ? _sites.TenantOfSite(id) : null;
        return tenant == _sites.DefaultTenantId ? null : tenant;
    }

    private static bool HasNoStoreOrPrivate(string cacheControl)
        => (cacheControl.Contains("no-store", StringComparison.OrdinalIgnoreCase)
            || cacheControl.Contains("private", StringComparison.OrdinalIgnoreCase));

    private bool IsExcludedPath(PathString path)
        => OnSegment(path, AdminPrefix)
            || OnSegment(path, PreviewConstants.PathPrefix)
            || OnSegment(path, "/api")
            || OnSegment(path, "/_content")
            || OnSegment(path, "/.well-known")
            || _uncachedPaths.Any(p => OnSegment(path, p))
            || _healthOptions.IsHealthPath(path.Value);

    /// <summary>Segment-boundary prefix match: <c>/wadmin</c> excludes <c>/wadmin/users</c>, not <c>/wadmin-x</c>.</summary>
    private static bool OnSegment(PathString path, string prefix)
    {
        if (!path.HasValue)
            return false;
        var value = path.Value!;
        return value.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
            && (value.Length == prefix.Length || value[prefix.Length] == '/');
    }
}
