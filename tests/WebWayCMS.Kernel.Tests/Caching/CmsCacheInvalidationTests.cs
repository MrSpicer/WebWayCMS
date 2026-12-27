using Microsoft.AspNetCore.OutputCaching;
using Microsoft.Extensions.Caching.Hybrid;
using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Caching;
using WebWayCMS.ContentZones;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.Caching;
using WebWayCMS.Data.Services.Settings;
using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Data.Services.Tenancy;
using WebWayCMS.Forms;
using WebWayCMS.Pages;

namespace WebWayCMS.Host.Tests.Caching;

[TestFixture]
public class CmsCacheInvalidationTests
{
    private CmsCacheGeneration _generation = null!;
    private IOutputCacheStore _outputStore = null!;
    private HybridCache _dataCache = null!;
    private ICMSRouteRegistry _routeRegistry = null!;
    private IWidgetRegistry _widgetRegistry = null!;
    private IPageControllerRegistry _pageControllerRegistry = null!;
    private IFormComponentRegistry _formComponentRegistry = null!;

    [SetUp]
    public void SetUp()
    {
        _generation = new CmsCacheGeneration();
        _outputStore = Substitute.For<IOutputCacheStore>();
        _dataCache = Substitute.For<HybridCache>();
        _routeRegistry = Substitute.For<ICMSRouteRegistry>();
        _widgetRegistry = Substitute.For<IWidgetRegistry>();
        _pageControllerRegistry = Substitute.For<IPageControllerRegistry>();
        _formComponentRegistry = Substitute.For<IFormComponentRegistry>();
    }

    private CmsCacheInvalidation New() =>
        new(_generation, _outputStore, _dataCache, _routeRegistry, _widgetRegistry, _pageControllerRegistry, _formComponentRegistry);

    [Test]
    public void Ctor_NullArguments_Throw()
    {
        var g = _generation;
        var o = _outputStore;
        var d = _dataCache;
        var r = _routeRegistry;
        var w = _widgetRegistry;
        var p = _pageControllerRegistry;
        var f = _formComponentRegistry;
        Assert.That(() => new CmsCacheInvalidation(null!, o, d, r, w, p, f), Throws.ArgumentNullException);
        Assert.That(() => new CmsCacheInvalidation(g, null!, d, r, w, p, f), Throws.ArgumentNullException);
        Assert.That(() => new CmsCacheInvalidation(g, o, null!, r, w, p, f), Throws.ArgumentNullException);
        Assert.That(() => new CmsCacheInvalidation(g, o, d, null!, w, p, f), Throws.ArgumentNullException);
        Assert.That(() => new CmsCacheInvalidation(g, o, d, r, null!, p, f), Throws.ArgumentNullException);
        Assert.That(() => new CmsCacheInvalidation(g, o, d, r, w, null!, f), Throws.ArgumentNullException);
        Assert.That(() => new CmsCacheInvalidation(g, o, d, r, w, p, null!), Throws.ArgumentNullException);
    }

    [Test]
    public async Task InvalidateAsync_EvictsOutputCacheDataCache_AndInvalidatesAllRegistries()
    {
        await New().InvalidateAsync(3);

        await _outputStore.Received(1).EvictByTagAsync(CmsPublicOutputCachePolicy.Tag, default);
        await _dataCache.Received(1).RemoveByTagAsync(HybridContentReadCache.Tag, default);
        _routeRegistry.Received(1).Invalidate();
        _widgetRegistry.Received(1).Invalidate();
        _pageControllerRegistry.Received(1).Invalidate();
        _formComponentRegistry.Received(1).Invalidate();
    }

    [Test]
    public void Ctor_GenerationChanged_EvictsEverything()
    {
        var finished = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _formComponentRegistry.When(r => r.Invalidate()).Do(_ => finished.TrySetResult());

        New();
        _generation.Advance(5);

        finished.Task.Wait(TimeSpan.FromSeconds(5));

        Assert.That(finished.Task.IsCompleted, Is.True, "invalidation did not reach the last registry");
    }

    [Test]
    public async Task InvalidateAsync_OutputEvictionFails_StillEvictsTheRest()
    {
        _outputStore.EvictByTagAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(ValueTask.FromException(new InvalidOperationException("output store down")));

        await New().InvalidateAsync(4);

        await _dataCache.Received(1).RemoveByTagAsync(HybridContentReadCache.Tag, default);
        _routeRegistry.Received(1).Invalidate();
        _widgetRegistry.Received(1).Invalidate();
        _pageControllerRegistry.Received(1).Invalidate();
        _formComponentRegistry.Received(1).Invalidate();
    }

    [Test]
    public async Task InvalidateAsync_DataEvictionFails_StillInvalidatesRegistries()
    {
        _dataCache.RemoveByTagAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(ValueTask.FromException(new InvalidOperationException("hybrid cache down")));

        await New().InvalidateAsync(4);

        _routeRegistry.Received(1).Invalidate();
        _widgetRegistry.Received(1).Invalidate();
        _pageControllerRegistry.Received(1).Invalidate();
        _formComponentRegistry.Received(1).Invalidate();
    }

    [Test]
    public async Task InvalidateAsync_RegistryInvalidationFails_DoesNotThrow()
    {
        _formComponentRegistry.When(r => r.Invalidate()).Throws(new InvalidOperationException("registry down"));

        Assert.That(async () => await New().InvalidateAsync(4), Throws.Nothing);

        await _outputStore.Received(1).EvictByTagAsync(CmsPublicOutputCachePolicy.Tag, default);
        await _dataCache.Received(1).RemoveByTagAsync(HybridContentReadCache.Tag, default);
        _routeRegistry.Received(1).Invalidate();
        _widgetRegistry.Received(1).Invalidate();
        _pageControllerRegistry.Received(1).Invalidate();
    }

    [Test]
    public async Task InvalidateAsync_ReloadsTheSitesToo()
    {
        var sites = Substitute.For<WebWayCMS.Data.Services.Sites.ISiteRegistry>();
        var invalidation = new CmsCacheInvalidation(_generation, _outputStore, _dataCache, _routeRegistry, _widgetRegistry,
            _pageControllerRegistry, _formComponentRegistry, sites);

        await invalidation.InvalidateAsync(1);

        sites.Received(1).Invalidate();
    }

    [Test]
    public async Task CatalogChanged_DropsTheSitesAndSettingsAtOnce_ThenEvicts()
    {
        var evicted = new TaskCompletionSource();
        _dataCache.When(d => d.RemoveByTagAsync(HybridContentReadCache.Tag, Arg.Any<CancellationToken>())).Do(_ => evicted.TrySetResult());
        var sites = Substitute.For<ISiteRegistry>();
        var connections = Substitute.For<ITenantConnectionResolver>();
        var settings = new SiteSettingCache();
        var loads = 0;
        void Read() => settings.Get(Guid.Empty, null, () => { loads++; return []; });
        _ = new CmsCacheInvalidation(_generation, _outputStore, _dataCache, _routeRegistry, _widgetRegistry, _pageControllerRegistry,
            _formComponentRegistry, sites, null, settings, connections);
        Read();

        _generation.AdvanceCatalog(1);
        Read();

        sites.Received().Invalidate();
        connections.Received(1).Invalidate();
        Assert.That(loads, Is.EqualTo(2));
        await evicted.Task.WaitAsync(TimeSpan.FromSeconds(10));
    }

    [Test]
    public void CatalogChanged_WithoutTenants_StillDropsTheRegistries()
    {
        New();

        _generation.AdvanceCatalog(1);

        _routeRegistry.Received().Invalidate();
    }

    /// <summary>The tags of the tenant that the change belongs to are evicted, and no other tenant's.</summary>
    [TestCase("site", true)]
    [TestCase("named", true)]
    [TestCase("site, no default known", true)]
    [TestCase("named, no default known", true)]
    [TestCase("default site", false)]
    [TestCase("named default", false)]
    [TestCase("named built-in default", false)]
    [TestCase("no site", false)]
    [TestCase("no site, no default known", false)]
    [TestCase("no scope", false)]
    public async Task GenerationChanged_EvictsTheTenantOfTheWork(string work, bool own)
    {
        var tenant = Guid.NewGuid();
        var defaultTenant = Guid.NewGuid();
        var site = Guid.NewGuid();
        var context = Substitute.For<ISiteContext>();
        context.SiteId.Returns(_ => work switch
        {
            "no site" or "no site, no default known" => null,
            "site" or "default site" or "site, no default known" => site,
            _ => throw new InvalidOperationException()
        });
        var sites = Substitute.For<ISiteRegistry>();
        sites.DefaultTenantId.Returns(work.EndsWith("no default known", StringComparison.Ordinal) ? null : defaultTenant);
        sites.TenantOfSite(site).Returns(work.StartsWith("site", StringComparison.Ordinal) ? tenant : defaultTenant);
        var evicted = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        _dataCache.When(d => d.RemoveByTagAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())).Do(c => evicted.TrySetResult(c.Arg<string>()));
        _ = new CmsCacheInvalidation(_generation, _outputStore, _dataCache, _routeRegistry, _widgetRegistry, _pageControllerRegistry,
            _formComponentRegistry, sites, context);

        using (work switch
        {
            "named" or "named, no default known" => TenantOverrideScope.Use(tenant),
            "named default" => TenantOverrideScope.Use(defaultTenant),
            "named built-in default" => TenantOverrideScope.Use(TenantDefaults.DefaultTenantId),
            _ => null
        })
            _generation.Advance(5);

        var suffix = own ? $":{tenant}" : string.Empty;
        Assert.That(await evicted.Task.WaitAsync(TimeSpan.FromSeconds(10)), Is.EqualTo(HybridContentReadCache.Tag + suffix));
        await _outputStore.Received(1).EvictByTagAsync(CmsPublicOutputCachePolicy.Tag + suffix, Arg.Any<CancellationToken>());
    }

    [Test]
    public void GenerationChanged_WithoutASiteContext_EvictsTheDefaultTenant()
    {
        _ = new CmsCacheInvalidation(_generation, _outputStore, _dataCache, _routeRegistry, _widgetRegistry, _pageControllerRegistry,
            _formComponentRegistry, Substitute.For<ISiteRegistry>());

        _generation.Advance(5);

        _outputStore.Received(1).EvictByTagAsync(CmsPublicOutputCachePolicy.Tag, Arg.Any<CancellationToken>());
    }
}
