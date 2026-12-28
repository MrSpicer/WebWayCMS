using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

using NSubstitute;
using NSubstitute.ExceptionExtensions;

using NUnit.Framework;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Sites;

namespace WebWayCMS.Data.Tests;

[TestFixture]
public class SiteRegistryTests
{
    private string _db = null!;
    private ServiceProvider _services = null!;

    [SetUp]
    public void SetUp()
    {
        _db = TestContexts.NewDb();
        var db = _db;
        _services = new ServiceCollection()
            .AddScoped(_ => TestContexts.Cms(db))
            .BuildServiceProvider();
    }

    [TearDown]
    public void TearDown() => _services.Dispose();

    private SiteRegistry NewRegistry() => new(_services.GetRequiredService<IServiceScopeFactory>());

    private async Task AddSiteAsync(Guid id, bool isDefault)
    {
        await using var ctx = TestContexts.Cms(_db);
        ctx.Set<SiteDTO>().Add(new SiteDTO { Id = id, Name = "S", IsDefault = isDefault });
        await ctx.SaveChangesAsync();
    }

    [Test]
    public void Constructor_NullScopeFactory_Throws()
        => Assert.That(() => new SiteRegistry(null!), Throws.ArgumentNullException);

    [Test]
    public async Task DefaultSiteId_LoadsTheDefaultSite()
    {
        var site = Guid.NewGuid();
        await AddSiteAsync(Guid.NewGuid(), isDefault: false);
        await AddSiteAsync(site, isDefault: true);

        Assert.That(NewRegistry().DefaultSiteId, Is.EqualTo(site));
    }

    [Test]
    public async Task DefaultSiteId_NoSite_IsNullAndNotMemoized()
    {
        var registry = NewRegistry();
        var before = registry.DefaultSiteId;
        var site = Guid.NewGuid();
        await AddSiteAsync(site, isDefault: true);

        Assert.Multiple(() =>
        {
            Assert.That(before, Is.Null);
            Assert.That(registry.DefaultSiteId, Is.EqualTo(site));
        });
    }

    [Test]
    public async Task DefaultSiteId_IsMemoizedOnceFound()
    {
        var site = Guid.NewGuid();
        await AddSiteAsync(site, isDefault: true);
        var registry = NewRegistry();
        _ = registry.DefaultSiteId;

        await using (var ctx = TestContexts.Cms(_db))
        {
            ctx.Set<SiteDTO>().RemoveRange(ctx.Set<SiteDTO>());
            await ctx.SaveChangesAsync();
        }

        Assert.That(registry.DefaultSiteId, Is.EqualTo(site));
    }

    [Test]
    public async Task ThemesOf_ReturnsTheSitesThemesAndNullForUnknown()
    {
        var site = Guid.NewGuid();
        await using (var ctx = TestContexts.Cms(_db))
        {
            ctx.Set<SiteDTO>().Add(new SiteDTO { Id = site, Name = "S", IsDefault = true, PublicTheme = "Pub", AdminTheme = "Adm" });
            await ctx.SaveChangesAsync();
        }
        var registry = NewRegistry();

        Assert.Multiple(() =>
        {
            Assert.That(registry.ThemesOf(site), Is.EqualTo(new SiteThemes("Pub", "Adm")));
            Assert.That(registry.ThemesOf(Guid.NewGuid()), Is.Null);
            Assert.That(registry.ThemesOf(null), Is.Null);
        });
    }

    [Test]
    public async Task Invalidate_MakesTheNextReadLoadAgain()
    {
        var first = Guid.NewGuid();
        await AddSiteAsync(first, isDefault: true);
        var registry = NewRegistry();
        _ = registry.SiteIds;
        var second = Guid.NewGuid();
        await AddSiteAsync(second, isDefault: false);

        var before = registry.SiteIds;
        registry.Invalidate();

        Assert.Multiple(() =>
        {
            Assert.That(before, Is.EqualTo(new[] { first }));
            Assert.That(registry.SiteIds, Is.EqualTo(new[] { first, second }));
        });
    }

    [Test]
    public async Task Snapshot_IsReloadedAfterItsTimeToLive()
    {
        await AddSiteAsync(Guid.NewGuid(), isDefault: true);
        var time = new ManualTimeProvider();
        var registry = new SiteRegistry(_services.GetRequiredService<IServiceScopeFactory>(), time);
        _ = registry.SiteIds;
        await AddSiteAsync(Guid.NewGuid(), isDefault: false);

        var before = registry.SiteIds.Count;
        time.Advance(SiteRegistry.TimeToLive);

        Assert.That((before, registry.SiteIds.Count), Is.EqualTo((1, 2)));
    }

    [Test]
    public async Task FailedReload_KeepsTheLastGoodSnapshot()
    {
        var site = Guid.NewGuid();
        await AddSiteAsync(site, isDefault: true);
        var real = _services.GetRequiredService<IServiceScopeFactory>();
        var factory = Substitute.For<IServiceScopeFactory>();
        factory.CreateScope().Returns(_ => real.CreateScope(), _ => throw new InvalidOperationException("down"), _ => real.CreateScope());
        var registry = new SiteRegistry(factory);
        _ = registry.DefaultSiteId;

        registry.Invalidate();

        Assert.That(registry.DefaultSiteId, Is.EqualTo(site));
    }

    /// <summary>
    /// The log sink tags each event with its site's tenant, so what the load itself logs (EF logs every command in
    /// Development, and a failed connection everywhere) asks the registry again on the same thread.
    /// </summary>
    [Test]
    public async Task Load_ThatAsksTheRegistryAgain_IsAnsweredFromTheLastSnapshotAndLoadsOnce()
    {
        var site = Guid.NewGuid();
        await AddSiteAsync(site, isDefault: true);
        var answers = new List<Guid?>();
        var scopes = Substitute.For<IServiceScopeFactory>();
        SiteRegistry registry = null!;
        scopes.CreateScope().Returns(_ =>
        {
            if (answers.Count > 5)
                throw new InvalidOperationException("The load recursed.");
            answers.Add(null);
            answers[^1] = registry.DefaultSiteId;
            return _services.CreateScope();
        });
        registry = new SiteRegistry(scopes);

        var first = registry.DefaultSiteId;
        registry.Invalidate();
        var second = registry.DefaultSiteId;

        Assert.Multiple(() =>
        {
            Assert.That(first, Is.EqualTo(site));
            Assert.That(second, Is.EqualTo(site));
            Assert.That(answers, Is.EqualTo(new Guid?[] { null, site }), "nothing is known in the first load, the old snapshot in the second");
        });
    }

    [Test]
    public async Task FailedReload_ThatAsksTheRegistryAgain_KeepsTheLastGoodSnapshotAndCanLoadLater()
    {
        var site = Guid.NewGuid();
        await AddSiteAsync(site, isDefault: true);
        var down = false;
        var attempts = 0;
        var scopes = Substitute.For<IServiceScopeFactory>();
        SiteRegistry registry = null!;
        scopes.CreateScope().Returns(call =>
        {
            if (!down)
                return _services.CreateScope();
            if (++attempts <= 5)
                _ = registry.DefaultSiteId;
            throw new InvalidOperationException("The database is down.");
        });
        registry = new SiteRegistry(scopes);
        _ = registry.DefaultSiteId;

        down = true;
        registry.Invalidate();
        var whileDown = registry.DefaultSiteId;
        var attemptsWhileDown = attempts;
        down = false;
        var other = Guid.NewGuid();
        await AddSiteAsync(other, isDefault: false);

        Assert.Multiple(() =>
        {
            Assert.That(whileDown, Is.EqualTo(site));
            Assert.That(attemptsWhileDown, Is.EqualTo(1));
            Assert.That(registry.SiteIds, Does.Contain(other), "the registry loads again after a failure");
        });
    }

    [Test]
    public void FailedFirstLoad_Throws()
    {
        var factory = Substitute.For<IServiceScopeFactory>();
        factory.CreateScope().Throws(new InvalidOperationException("down"));

        Assert.That(() => new SiteRegistry(factory).DefaultSiteId, Throws.InvalidOperationException);
    }

    [Test]
    public async Task ConcurrentFirstReads_ShareOneLoad()
    {
        await AddSiteAsync(Guid.NewGuid(), isDefault: true);
        var real = _services.GetRequiredService<IServiceScopeFactory>();
        var loads = 0;
        var started = new ManualResetEventSlim();
        var release = new ManualResetEventSlim();
        var factory = Substitute.For<IServiceScopeFactory>();
        factory.CreateScope().Returns(_ =>
        {
            Interlocked.Increment(ref loads);
            started.Set();
            release.Wait();
            return real.CreateScope();
        });
        var registry = new SiteRegistry(factory);

        var first = Task.Run(() => registry.DefaultSiteId);
        started.Wait();
        var waiting = new Thread(() => _ = registry.DefaultSiteId);
        waiting.Start();
        SpinWait.SpinUntil(() => waiting.ThreadState.HasFlag(ThreadState.WaitSleepJoin), TimeSpan.FromSeconds(10));
        release.Set();
        await first;
        waiting.Join();

        Assert.That(loads, Is.EqualTo(1));
    }

    [Test]
    public async Task Hostnames_NameTheirSiteAndKind()
    {
        var site = Guid.NewGuid();
        await AddSiteAsync(site, isDefault: true);
        var registry = NewRegistry();
        var usedBefore = registry.UsesHostnameKinds;
        await using (var ctx = TestContexts.Cms(_db))
        {
            ctx.Set<SiteHostnameDTO>().Add(new SiteHostnameDTO { Id = Guid.NewGuid(), SiteId = site, Hostname = "www.example.com", Kind = SiteHostnameKind.Public });
            await ctx.SaveChangesAsync();
        }
        registry.Invalidate();

        Assert.Multiple(() =>
        {
            Assert.That(usedBefore, Is.False);
            Assert.That(registry.UsesHostnameKinds, Is.True);
            Assert.That(registry.FindHostname("www.example.com"), Is.EqualTo(new SiteHostnameInfo(site, SiteHostnameKind.Public)));
            Assert.That(registry.FindHostname("other.example.com"), Is.Null);
            Assert.That(() => registry.FindHostname(null!), Throws.ArgumentNullException);
        });
    }

    private async Task AddCultureAsync(Guid siteId, string culture, bool isDefault, int order, bool isPublic = true)
    {
        await using var ctx = TestContexts.Cms(_db);
        ctx.Set<SiteCultureDTO>().Add(new SiteCultureDTO
        {
            Id = Guid.NewGuid(),
            SiteId = siteId,
            Culture = culture,
            IsDefault = isDefault,
            IsPublic = isPublic,
            Order = order
        });
        await ctx.SaveChangesAsync();
    }

    [Test]
    public async Task Cultures_LoadsThePublicFlag()
    {
        var site = Guid.NewGuid();
        await AddSiteAsync(site, isDefault: true);
        await AddCultureAsync(site, "en-us", isDefault: true, order: 0);
        await AddCultureAsync(site, "es", isDefault: false, order: 1, isPublic: false);

        var cultures = NewRegistry().CulturesOf(site);

        Assert.That(cultures.Select(c => (c.Culture, c.IsPublic)), Is.EqualTo(new[]
        {
            ("en-us", true),
            ("es", false)
        }));
    }

    [Test]
    public async Task Cultures_LoadsThemDefaultFirstThenByOrder()
    {
        var site = Guid.NewGuid();
        await AddSiteAsync(site, isDefault: true);
        await AddCultureAsync(site, "fr", isDefault: false, order: 2);
        await AddCultureAsync(site, "en-us", isDefault: true, order: 1);
        await AddCultureAsync(site, "de", isDefault: false, order: 0);

        var cultures = NewRegistry().CulturesOf(site);

        Assert.That(cultures.Select(c => (c.Culture, c.IsDefault, c.Order)), Is.EqualTo(new[]
        {
            ("en-us", true, 1),
            ("de", false, 0),
            ("fr", false, 2)
        }));
    }

    [Test]
    public async Task Cultures_NoRows_IsEmptyAndMemoized()
    {
        var site = Guid.NewGuid();
        await AddSiteAsync(site, isDefault: true);
        var registry = NewRegistry();
        var before = registry.CulturesOf(site);
        await AddCultureAsync(site, "fr", isDefault: true, order: 0);

        // A default-only site keeps its empty answer (otherwise every public request would query the database).
        Assert.Multiple(() =>
        {
            Assert.That(before, Is.Empty);
            Assert.That(registry.CulturesOf(site), Is.Empty);
        });
    }

    [Test]
    public async Task Cultures_IsMemoizedOnceLoaded()
    {
        var site = Guid.NewGuid();
        await AddSiteAsync(site, isDefault: true);
        await AddCultureAsync(site, "fr", isDefault: true, order: 0);
        var registry = NewRegistry();
        _ = registry.CulturesOf(site);

        await using (var ctx = TestContexts.Cms(_db))
        {
            ctx.Set<SiteCultureDTO>().RemoveRange(ctx.Set<SiteCultureDTO>());
            await ctx.SaveChangesAsync();
        }

        Assert.That(registry.CulturesOf(site).Single().Culture, Is.EqualTo("fr"));
    }

    [Test]
    public async Task CulturesOf_IsPerSite_EmptyForAnUnknownOrNoSite()
    {
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        await AddSiteAsync(first, isDefault: true);
        await AddSiteAsync(second, isDefault: false);
        await AddCultureAsync(first, "fr", isDefault: false, order: 1);
        await AddCultureAsync(second, "es", isDefault: false, order: 1);
        var registry = NewRegistry();

        Assert.Multiple(() =>
        {
            Assert.That(registry.CulturesOf(first).Single().Culture, Is.EqualTo("fr"));
            Assert.That(registry.CulturesOf(second).Single().Culture, Is.EqualTo("es"));
            Assert.That(registry.CulturesOf(Guid.NewGuid()), Is.Empty);
            Assert.That(registry.CulturesOf(null), Is.Empty);
        });
    }
}
