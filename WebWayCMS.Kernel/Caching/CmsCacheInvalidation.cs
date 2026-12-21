using Microsoft.AspNetCore.OutputCaching;

using Microsoft.Extensions.Caching.Hybrid;

using Serilog;

using WebWayCMS.ContentZones;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.Caching;
using WebWayCMS.Data.Services.Settings;
using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Data.Services.Tenancy;
using WebWayCMS.Forms;
using WebWayCMS.Pages;

namespace WebWayCMS.Caching;

/// <summary>
/// The local half of cross-host invalidation: when the generation moves (this host's own write
/// through <see cref="PublicContentChangeInterceptor"/>, or another host's write picked up by
/// <see cref="CacheGenerationMonitor"/>), evict the output cache by <see cref="CmsPublicOutputCachePolicy.Tag"/>,
/// evict the data cache by <see cref="HybridContentReadCache.Tag"/>, and drop the in-memory
/// registries: the sites and their settings, and the four (routes, widgets, page types, form components) that the seeder may have rewritten.
/// Each step is independent: one failing target never blocks the others, and a failure never
/// surfaces to the writer — the cache TTL is the backstop.
/// </summary>
public sealed class CmsCacheInvalidation
{
    private readonly IOutputCacheStore _outputCacheStore;
    private readonly HybridCache _dataCache;
    private readonly ICMSRouteRegistry _routeRegistry;
    private readonly IWidgetRegistry _widgetRegistry;
    private readonly IPageControllerRegistry _pageControllerRegistry;
    private readonly IFormComponentRegistry _formComponentRegistry;
    private readonly ISiteRegistry? _siteRegistry;
    private readonly ISiteContext? _siteContext;
    private readonly SiteSettingCache? _settings;
    private readonly ITenantConnectionResolver? _connections;
    private readonly ILogger _logger = Log.ForContext<CmsCacheInvalidation>();

    public CmsCacheInvalidation(
        ICmsCacheGeneration generation,
        IOutputCacheStore outputCacheStore,
        HybridCache dataCache,
        ICMSRouteRegistry routeRegistry,
        IWidgetRegistry widgetRegistry,
        IPageControllerRegistry pageControllerRegistry,
        IFormComponentRegistry formComponentRegistry,
        ISiteRegistry? siteRegistry = null,
        ISiteContext? siteContext = null,
        SiteSettingCache? settings = null,
        ITenantConnectionResolver? connections = null)
    {
        _outputCacheStore = outputCacheStore ?? throw new ArgumentNullException(nameof(outputCacheStore));
        _dataCache = dataCache ?? throw new ArgumentNullException(nameof(dataCache));
        _routeRegistry = routeRegistry ?? throw new ArgumentNullException(nameof(routeRegistry));
        _widgetRegistry = widgetRegistry ?? throw new ArgumentNullException(nameof(widgetRegistry));
        _pageControllerRegistry = pageControllerRegistry ?? throw new ArgumentNullException(nameof(pageControllerRegistry));
        _formComponentRegistry = formComponentRegistry ?? throw new ArgumentNullException(nameof(formComponentRegistry));
        _siteRegistry = siteRegistry;
        _siteContext = siteContext;
        _settings = settings;
        _connections = connections;
        (generation ?? throw new ArgumentNullException(nameof(generation))).Changed += OnGenerationChanged;
        generation.CatalogChanged += OnCatalogChanged;
    }

    /// <summary>
    /// A tenant, site, host name, language or setting changed: every tenant's pages may show it, and their keys have
    /// moved already, so only what is not keyed by them is dropped.
    /// </summary>
    private void OnCatalogChanged()
    {
        // The next requests must not find the old sites, so not after the evictions.
        InvalidateRegistries("catalog");
        _connections?.Invalidate();
        _ = InvalidateAsync(0, null);
    }

    private void OnGenerationChanged(long value)
    {
        var tenant = CurrentTenant();
        _ = InvalidateAsync(value, tenant);
    }

    [System.Diagnostics.CodeAnalysis.ExcludeFromCodeCoverage]
    private Guid? CurrentTenant()
    {
        if (_siteRegistry == null || _siteContext == null)
            return null;
        // Work that names its tenant (a poll of its stamp, provisioning) has no site.
        if (TenantOverrideScope.TenantId is { } named)
            return named == _siteRegistry.DefaultTenantId || named == TenantDefaults.DefaultTenantId ? null : named;
        Guid? site;
        try
        {
            site = _siteContext.SiteId;
        }
        catch (InvalidOperationException)
        {
            return null;
        }
        var tenant = site is { } id ? _siteRegistry.TenantOfSite(id) : null;
        return tenant == _siteRegistry.DefaultTenantId ? null : tenant;
    }

    /// <summary>Evicts every cache layer for a generation bump; never throws.</summary>
    public Task InvalidateAsync(long generation) => InvalidateAsync(generation, null);

    /// <summary>Evicts every cache layer for a generation bump of <paramref name="tenant"/>; never throws.</summary>
    public async Task InvalidateAsync(long generation, Guid? tenant)
    {
        var outputTag = tenant is null ? CmsPublicOutputCachePolicy.Tag : $"{CmsPublicOutputCachePolicy.Tag}:{tenant}";
        var dataTag = tenant is null ? HybridContentReadCache.Tag : $"{HybridContentReadCache.Tag}:{tenant}";
        try
        {
            await _outputCacheStore.EvictByTagAsync(outputTag, default);
        }
        catch (Exception ex)
        {
            _logger.Warning(ex, "Output cache tag eviction failed (generation {Generation})", generation);
        }

        try
        {
            await _dataCache.RemoveByTagAsync(dataTag, default);
        }
        catch (Exception ex)
        {
            _logger.Warning(ex, "Data cache tag eviction failed (generation {Generation})", generation);
        }

        InvalidateRegistries(generation);
    }

    private void InvalidateRegistries(object generation)
    {
        try
        {
            _siteRegistry?.Invalidate();
            _settings?.Invalidate();
            _routeRegistry.Invalidate();
            _widgetRegistry.Invalidate();
            _pageControllerRegistry.Invalidate();
            _formComponentRegistry.Invalidate();
        }
        catch (Exception ex)
        {
            _logger.Warning(ex, "Registry invalidation failed (generation {Generation})", generation);
        }
    }
}
