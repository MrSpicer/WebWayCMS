using Microsoft.EntityFrameworkCore;

using NUnit.Framework;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Settings;

namespace WebWayCMS.Data.Tests;

[TestFixture]
public class SiteSettingCacheTests
{
    private static readonly Guid Tenant = Guid.NewGuid();
    private static readonly Guid Site = Guid.NewGuid();

    private readonly ManualTimeProvider _time = new();
    private SiteSettingCache _cache = null!;
    private int _loads;

    [SetUp]
    public void SetUp() => (_cache, _loads) = (new SiteSettingCache(_time), 0);

    private IReadOnlyList<SiteSettingDTO> Load()
    {
        _loads++;
        return [new SiteSettingDTO { Key = "Smtp:Host", Value = $"v{_loads}" }];
    }

    private static IReadOnlyList<SiteSettingDTO> Down() => throw new InvalidOperationException("down");

    private string Value(Func<IReadOnlyList<SiteSettingDTO>>? load = null) => _cache.Get(Tenant, Site, load ?? Load).Single().Value;

    [Test]
    public void Get_LoadsOncePerSite_UntilStaleOrInvalidated()
    {
        Assert.That(() => _cache.Get(Tenant, Site, null!), Throws.ArgumentNullException);
        Assert.That((Value(), Value()), Is.EqualTo(("v1", "v1")));
        _cache.Get(Tenant, null, Load);
        Assert.That(_loads, Is.EqualTo(2), "another site has its own");

        _cache.Invalidate();
        Assert.That(Value(), Is.EqualTo("v3"));

        _time.Advance(SiteSettingCache.TimeToLive);
        Assert.That(Value(), Is.EqualTo("v4"));
    }

    [Test]
    public void Get_InvalidatedWhileLoading_LoadsAgain()
    {
        Value(() =>
        {
            _cache.Invalidate();
            return Load();
        });

        Assert.That(Value(), Is.EqualTo("v2"));
    }

    [Test]
    public void Get_ReloadFails_ServesTheLastKnown_ElseThrows()
    {
        Assert.That(() => Value(Down), Throws.InvalidOperationException);
        Value();
        _cache.Invalidate();

        Assert.That(Value(Down), Is.EqualTo("v1"));
        Assert.That(Value(), Is.EqualTo("v2"), "a failure is not kept");
    }

    [Test]
    public async Task Get_ConcurrentReaders_ShareOneLoad()
    {
        using var loading = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var first = Task.Run(() => Value(() =>
        {
            loading.Set();
            release.Wait();
            return Load();
        }));
        loading.Wait();
        var second = Task.Run(() => Value());
        await Task.Delay(100);
        release.Set();

        Assert.That((await first, await second), Is.EqualTo(("v1", "v1")));
    }

    [Test]
    public async Task SiteSettings_ShareTheCache_AndASaveIsSeenAtOnce()
    {
        var db = TestContexts.NewDb();
        SiteSettings NewRequest() => new(new CatalogDbContext(new DbContextOptionsBuilder<CatalogDbContext>().UseInMemoryDatabase(db).Options), null, cache: _cache);
        var tenant = WebWayCMS.Data.Services.Tenancy.TenantDefaults.DefaultTenantId;

        Assert.That(NewRequest().Get("Smtp:Host"), Is.Null);
        await NewRequest().SetAsync(SiteSettingScope.Tenant, tenant, "Smtp:Host", "a", false);
        Assert.That(NewRequest().Get("Smtp:Host"), Is.EqualTo("a"));

        await using var elsewhere = new CatalogDbContext(new DbContextOptionsBuilder<CatalogDbContext>().UseInMemoryDatabase(db).Options);
        elsewhere.SiteSettings.Single().Value = "b";
        await elsewhere.SaveChangesAsync();
        Assert.That(NewRequest().Get("Smtp:Host"), Is.EqualTo("a"), "kept between requests");
        _cache.Invalidate();
        Assert.That(NewRequest().Get("Smtp:Host"), Is.EqualTo("b"));
    }

    [Test]
    public void SiteSettings_NothingKnownAndTheDatabaseIsDown_Throws()
    {
        var down = new CatalogDbContext(new DbContextOptionsBuilder<CatalogDbContext>().UseInMemoryDatabase(TestContexts.NewDb()).Options);
        down.Dispose();

        Assert.That(() => new SiteSettings(down, null, cache: _cache).Get("Smtp:Host"), Throws.InstanceOf<SiteSettingsUnavailableException>());
        Assert.That(() => new SiteSettings(down, null).Get("Smtp:Host"), Throws.InstanceOf<SiteSettingsUnavailableException>());
    }
}
