using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.Caching;
using WebWayCMS.Data.Services.Lifecycle;
using WebWayCMS.Data.Services.Registrations;
using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Data.Services.Variants;
using WebWayCMS.Data.Tests.Lifecycle;

namespace WebWayCMS.Data.Tests;

/// <summary>What keeps two sites in one database apart: routes, the seed ledger, relations, registries and events.</summary>
[TestFixture]
public class PerSiteServicesTests
{
    private static readonly Guid SiteA = Guid.Parse("a0000000-0000-4000-8000-000000000001");
    private static readonly Guid SiteB = Guid.Parse("b0000000-0000-4000-8000-000000000002");

    private string _db = null!;

    [SetUp]
    public void SetUp() => _db = TestContexts.NewDb();

    private CMSRouteService Routes(Guid site, ISiteRegistry? sites = null)
        => new(SiteContexts.Cms(_db, site), Substitute.For<ICMSRouteRegistry>(), siteRegistry: sites);

    private async Task<Guid> NodeInAsync(Guid site, bool isDeleted = false)
    {
        await using var ctx = TestContexts.Cms(_db);
        var node = new ContentNode { Id = Guid.NewGuid(), ContentTypeKey = "pages", SiteId = site, IsDeleted = isDeleted };
        ctx.Set<ContentNode>().Add(node);
        await ctx.SaveChangesAsync();
        return node.Id;
    }

    [Test]
    public async Task Routes_TheSamePatternExistsOnceInEachSite()
    {
        var first = await Routes(SiteA).UpsertAsync(new CMSRouteDTO { Pattern = "/about", OwningContentNodeId = await NodeInAsync(SiteA) });
        var availableInB = await Routes(SiteB).IsPatternAvailableAsync("/about");
        var availableInA = await Routes(SiteA).IsPatternAvailableAsync("/about");
        var second = await Routes(SiteB).UpsertAsync(new CMSRouteDTO { Pattern = "/about", OwningContentNodeId = await NodeInAsync(SiteB) });
        var again = await Routes(SiteB).UpsertAsync(new CMSRouteDTO { Pattern = "/about", OwningContentNodeId = await NodeInAsync(SiteB) });

        Assert.Multiple(async () =>
        {
            Assert.That(first.Success && second.Success, Is.True);
            Assert.That((availableInA, availableInB), Is.EqualTo((false, true)));
            Assert.That(again.Success, Is.False);
            Assert.That((await Routes(SiteA).GetActiveRoutesAsync()).Single().SiteId, Is.EqualTo(SiteA));
            Assert.That((await Routes(SiteB).GetActiveRoutesAsync()).Single().SiteId, Is.EqualTo(SiteB));
        });
    }

    [Test]
    public async Task Routes_ReservedCulturePrefixes_AreTheRoutesOwnSites()
    {
        var sites = Substitute.For<ISiteRegistry>();
        sites.CulturesOf(SiteA).Returns([new SiteCultureInfo("fr", false, 1)]);
        sites.CulturesOf(SiteB).Returns([]);

        Assert.Multiple(async () =>
        {
            Assert.That((await Routes(SiteA, sites).UpsertAsync(new CMSRouteDTO { Pattern = "/fr/x" })).Success, Is.False);
            Assert.That((await Routes(SiteB, sites).UpsertAsync(new CMSRouteDTO { Pattern = "/fr/x" })).Success, Is.True);
        });
    }

    [Test]
    public async Task SeedLedger_OneSeedItem_HasItsOwnRowInEachSite()
    {
        var seed = Guid.NewGuid();
        ContentSeedRecordService Ledger(Guid site) => new(SiteContexts.Cms(_db, site));
        ContentSeedRecordDTO Row(Guid node) => new() { SeedId = seed, NodeId = node, ContentTypeKey = "pages", ContentHash = "h", Source = "s" };
        var (a, b) = (Guid.NewGuid(), Guid.NewGuid());

        await Ledger(SiteA).UpsertAsync(Row(a));
        var unseen = await Ledger(SiteB).GetAnyAsync(seed);
        await Ledger(SiteB).UpsertAsync(Row(b));

        Assert.Multiple(async () =>
        {
            Assert.That(unseen, Is.Null);
            Assert.That((await Ledger(SiteA).GetAsync(seed))!.NodeId, Is.EqualTo(a));
            Assert.That((await Ledger(SiteB).GetAsync(seed))!.NodeId, Is.EqualTo(b));
        });
    }

    [Test]
    public async Task Relations_AnyInAnotherSite_NamesOnlyOtherSitesLiveNodes()
    {
        var mine = await NodeInAsync(SiteA);
        var theirs = await NodeInAsync(SiteB);
        var deleted = await NodeInAsync(SiteB, isDeleted: true);
        var relations = new ContentRelations(SiteContexts.Cms(_db, SiteA));
        var unscoped = new ContentRelations(TestContexts.Cms(_db));

        Assert.Multiple(async () =>
        {
            Assert.That(await relations.AnyInAnotherSiteAsync([theirs]), Is.True);
            Assert.That(await relations.AnyInAnotherSiteAsync([mine, deleted, Guid.NewGuid()]), Is.False);
            Assert.That(await relations.AnyInAnotherSiteAsync([]), Is.False);
            Assert.That(await unscoped.AnyInAnotherSiteAsync([theirs]), Is.False);
            Assert.That(async () => await relations.AnyInAnotherSiteAsync(null!), Throws.ArgumentNullException);
        });
    }

    [Test]
    public async Task Relations_PublishedTargets_AreCachedPerSite()
    {
        var cache = new FakeContentReadCache();
        foreach (var site in new[] { SiteA, SiteB })
            await new ContentRelations(SiteContexts.Cms(_db, site), new TestReadContext(ContentReadMode.Published), cache)
                .GetTargetsAtReadContextAsync(Guid.Empty, "Image");

        Assert.That(cache.Keys.Distinct().Count(), Is.EqualTo(2));
    }

    [Test]
    public async Task RegistryCache_HasOneSnapshotPerSite_LoadedInThatSite_AllInvalidatedTogether()
    {
        var site = new TestSiteContext(SiteA);
        var loadedIn = new List<Guid?>();
        using var services = new ServiceCollection().BuildServiceProvider();
        var cache = new RegistryCache<string>("test", services.GetRequiredService<IServiceScopeFactory>(), (_, _) =>
        {
            loadedIn.Add(new SiteScope().SiteId);
            return Task.FromResult("of " + new SiteScope().SiteId);
        }, "empty", TimeSpan.FromHours(1), siteContext: site);

        var a = await cache.GetAsync();
        site.SiteId = SiteB;
        var b = cache.Get();
        site.SiteId = SiteA;
        var cached = cache.Get();
        cache.Invalidate();
        cache.Get();
        site.SiteId = SiteB;
        await cache.GetAsync();

        Assert.Multiple(() =>
        {
            Assert.That((a, b, cached), Is.EqualTo(("of " + SiteA, "of " + SiteB, a)));
            Assert.That(loadedIn, Is.EqualTo(new Guid?[] { SiteA, SiteB, SiteA, SiteB }));
            Assert.That(new SiteScope().IsOpen, Is.False);
        });
    }

    [Test]
    public async Task LifecycleHandlers_RunInTheSiteOfTheWrite()
    {
        Guid? seen = null;
        var handler = Substitute.For<IContentLifecycleHandler>();
        handler.HandleAsync(Arg.Any<ContentLifecycleEvent>(), Arg.Any<CancellationToken>())
            .Returns(_ => { seen = new SiteScope().SiteId; return Task.CompletedTask; });
        var harness = new LifecycleHarness(SiteContexts.Cms(_db, SiteB), handlers: handler);

        await harness.Lifecycle.RunAsync(new ContentOperation(ContentLifecycleAction.Save, "pages", Guid.NewGuid()), async ct =>
        {
            await harness.Lifecycle.RecordAsync(LifecycleHarness.Change(), ct);
            return true;
        }, _ => false);

        Assert.That((seen, new SiteScope().IsOpen), Is.EqualTo(((Guid?)SiteB, false)));
    }

    [TestCase(EntityState.Added)]
    [TestCase(EntityState.Modified)]
    [TestCase(EntityState.Deleted)]
    public void PublicChange_HostNameOrLanguageOfASite(EntityState state)
    {
        using var ctx = TestContexts.Cms(_db);
        ctx.Entry(new SiteHostnameDTO { Id = Guid.NewGuid(), Hostname = "h" }).State = state;
        var hostname = PublicContentChangeDetector.IsPublicChange(ctx.ChangeTracker.Entries());
        ctx.ChangeTracker.Clear();
        ctx.Entry(new SiteCultureDTO { Id = Guid.NewGuid(), Culture = "fr" }).State = state;

        Assert.That((hostname, PublicContentChangeDetector.IsPublicChange(ctx.ChangeTracker.Entries())), Is.EqualTo((true, true)));
    }

    [Test]
    public void PublicChange_AnotherDefaultSite_ButNotAnUntouchedHostName()
    {
        using var ctx = TestContexts.Cms(_db);
        ctx.Attach(new SiteHostnameDTO { Id = Guid.NewGuid(), Hostname = "h" });
        ctx.Attach(new SiteCultureDTO { Id = Guid.NewGuid(), Culture = "fr" });
        var site = new SiteDTO { Id = Guid.NewGuid(), Name = "S" };
        ctx.Attach(site);
        var untouched = PublicContentChangeDetector.IsPublicChange(ctx.ChangeTracker.Entries());
        site.IsDefault = true;
        ctx.ChangeTracker.DetectChanges();

        Assert.That((untouched, PublicContentChangeDetector.IsPublicChange(ctx.ChangeTracker.Entries())), Is.EqualTo((false, true)));
    }
}
