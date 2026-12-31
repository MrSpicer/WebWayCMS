using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

using NUnit.Framework;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Settings;
using WebWayCMS.Data.Services.Sites;

namespace WebWayCMS.Data.Tests;

/// <summary>The sites of an isolated host, from its tenants' own databases.</summary>
[TestFixture]
public class IsolatedSiteRegistryTests
{
    private static readonly Guid TenantA = Guid.NewGuid();
    private static readonly Guid TenantB = Guid.NewGuid();
    private static readonly Guid SiteA = Guid.NewGuid();
    private static readonly Guid SiteA2 = Guid.NewGuid();
    private static readonly Guid SiteB = Guid.NewGuid();

    private readonly ManualTimeProvider _time = new();
    private string _run = null!;
    private HashSet<string> _down = null!;
    private int _opened;
    private TenancyOptions _options = null!;

    [SetUp]
    public async Task SetUp()
    {
        (_run, _down, _opened) = (TestContexts.NewDb(), [], 0);
        _options = new TenancyOptions
        {
            Mode = "Isolated",
            Tenants = [new() { TenantId = TenantA, ConnectionString = "a" }, new() { TenantId = TenantB, ConnectionString = "b" }]
        };
        await AddAsync("a",
            new SiteDTO
            {
                Id = SiteA, TenantId = TenantA, Name = "A", PublicTheme = "Pub", AdminTheme = "Adm",
                Hostnames = [Host("z.example.com"), Host("a.example.com", SiteHostnameKind.Public, true)],
                Cultures = [Culture("fr", 1), Culture("en-us", 2, true)]
            },
            new SiteDTO { Id = SiteA2, TenantId = TenantA, Name = "A2" },
            new SiteDTO { Id = Guid.NewGuid(), TenantId = Guid.NewGuid(), Name = "Not this tenant's" });
        await AddAsync("b", new SiteDTO { Id = SiteB, TenantId = TenantB, Name = "B", Hostnames = [Host("a.example.com"), Host("b.example.com")] });
    }

    private static SiteHostnameDTO Host(string name, SiteHostnameKind kind = SiteHostnameKind.Both, bool primary = false)
        => new() { Id = Guid.NewGuid(), Hostname = name, Kind = kind, IsPrimary = primary };

    private static SiteCultureDTO Culture(string culture, int order, bool isDefault = false)
        => new() { Id = Guid.NewGuid(), Culture = culture, Order = order, IsDefault = isDefault };

    private CatalogDbContext Open(string connection)
    {
        _opened++;
        return _down.Contains(connection)
            ? throw new InvalidOperationException("down")
            : new CatalogDbContext(new DbContextOptionsBuilder<CatalogDbContext>().UseInMemoryDatabase(_run + connection).Options);
    }

    private async Task AddAsync(string connection, params SiteDTO[] sites)
    {
        await using var context = Open(connection);
        context.Sites.AddRange(sites);
        await context.SaveChangesAsync();
    }

    private IsolatedSiteRegistry Registry() => new(Options.Create(_options), Open, _time);

    /// <summary>The log sink asks for the site's tenant, so what a load logs asks the registry again on the same thread.</summary>
    [Test]
    public void Load_ThatAsksTheRegistryAgain_IsAnsweredFromTheLastSnapshotAndLoadsOnce()
    {
        var answers = new List<int>();
        IsolatedSiteRegistry registry = null!;
        registry = new IsolatedSiteRegistry(Options.Create(_options), connection =>
        {
            if (answers.Count > 5)
                throw new InvalidOperationException("The load recursed.");
            answers.Add(-1);
            var index = answers.Count - 1;
            answers[index] = registry.SiteIds.Count;
            return Open(connection);
        }, _time);

        var first = registry.SiteIds.Count;
        _down = ["a", "b"];
        registry.Invalidate();
        var second = registry.SiteIds.Count;

        Assert.Multiple(() =>
        {
            Assert.That(first, Is.EqualTo(3));
            Assert.That(second, Is.EqualTo(3));
            Assert.That(answers, Is.EqualTo(new[] { 0, 0, 3, 3 }), "one read per tenant and load");
        });
    }

    [Test]
    public async Task ConcurrentFirstReads_ShareOneLoad()
    {
        var before = _opened;
        using var started = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var registry = new IsolatedSiteRegistry(Options.Create(_options), connection =>
        {
            started.Set();
            release.Wait();
            return Open(connection);
        }, _time);

        var first = Task.Run(() => registry.SiteIds.Count);
        started.Wait();
        var waiting = new Thread(() => _ = registry.SiteIds);
        waiting.Start();
        SpinWait.SpinUntil(() => waiting.ThreadState.HasFlag(ThreadState.WaitSleepJoin), TimeSpan.FromSeconds(10));
        release.Set();
        await first;
        waiting.Join();

        Assert.That(_opened - before, Is.EqualTo(2), "one read per tenant");
    }

    [Test]
    public void ItKnowsTheServedTenantsSites()
    {
        var sites = Registry();

        Assert.Multiple(() =>
        {
            Assert.That(sites.SiteIds, Is.EqualTo(new[] { SiteA, SiteA2, SiteB }));
            Assert.That(sites.DefaultSiteId, Is.EqualTo(SiteA));
            Assert.That(sites.DefaultTenantId, Is.EqualTo(TenantA));
            Assert.That(sites.TenantIds, Is.EqualTo(new[] { TenantA, TenantB }));
            Assert.That(sites.TenantOfSite(SiteB), Is.EqualTo(TenantB));
            Assert.That(sites.TenantOfSite(null), Is.Null);
            Assert.That(sites.TenantOfSite(Guid.NewGuid()), Is.Null);
            Assert.That(sites.SiteIdsOfTenant(TenantA), Is.EqualTo(new[] { SiteA, SiteA2 }));
            Assert.That(sites.UsesHostnameKinds, Is.True);
            Assert.That(sites.PrimaryHostname(SiteA), Is.EqualTo("a.example.com"));
            Assert.That(sites.PrimaryHostname(SiteA2), Is.Null);
            Assert.That((sites.PublicHostname(SiteA2), sites.AdminHostname(SiteA2)), Is.EqualTo(((string?)null, (string?)null)));
            Assert.That((sites.PublicHostname(null), sites.AdminHostname(null)), Is.EqualTo(((string?)null, (string?)null)));
            Assert.That(sites.PrimaryHostname(null), Is.Null);
            Assert.That(sites.CulturesOf(SiteA).Select(c => c.Culture), Is.EqualTo(new[] { "en-us", "fr" }));
            Assert.That(sites.CulturesOf(null), Is.Empty);
            Assert.That(sites.FindHostname("b.example.com")!.SiteId, Is.EqualTo(SiteB));
            Assert.That(sites.FindHostname("a.example.com")!.SiteId, Is.EqualTo(SiteA), "a name two tenants claim goes to the first");
            Assert.That(sites.FindHostname("other.example.com"), Is.Null);
            Assert.That(sites.ThemesOf(SiteA), Is.EqualTo(new SiteThemes("Pub", "Adm")));
            Assert.That(sites.ThemesOf(SiteA2), Is.EqualTo(new SiteThemes(null, null)));
            Assert.That(sites.ThemesOf(null), Is.Null);
            Assert.That(() => sites.FindHostname(null!), Throws.ArgumentNullException);
            Assert.That(() => new IsolatedSiteRegistry(null!), Throws.ArgumentNullException);
        });
    }

    [Test]
    public void ATenantLimitedToSites_ServesOnlyThose()
    {
        _options.Tenants[0].Sites = [SiteA2];

        Assert.That(Registry().SiteIds, Is.EqualTo(new[] { SiteA2, SiteB }));
    }

    [Test]
    public async Task ADisabledTenant_IsKnownButNotActive_UntilItIsOnAgain()
    {
        await using var database = Open("b");
        var mark = database.SiteSettings.Add(new SiteSettingDTO
        {
            Id = Guid.NewGuid(), Scope = SiteSettingScope.Tenant, ScopeId = TenantB, Key = SiteSettingKeys.TenantDisabled, Value = "true"
        });
        await database.SaveChangesAsync();
        var sites = Registry();

        Assert.Multiple(() =>
        {
            Assert.That(sites.FindHostname("b.example.com")!.SiteId, Is.EqualTo(SiteB), "its host answers 503, not another site");
            Assert.That(sites.TenantIds, Is.EqualTo(new[] { TenantA }));
            Assert.That((sites.IsTenantActive(SiteA), sites.IsTenantActive(SiteB)), Is.EqualTo((true, false)));
        });

        database.Remove(mark.Entity);
        await database.SaveChangesAsync();
        _time.Advance(IsolatedSiteRegistry.TimeToLive);
        Assert.That(sites.IsTenantActive(SiteB), Is.True);
    }

    [Test]
    public void OneTenantIsDown_TheOthersAreServed_AndItIsTriedAgainSoon()
    {
        _down.Add("a");
        var sites = Registry();
        Assert.That(sites.SiteIds, Is.EqualTo(new[] { SiteB }));
        Assert.That(sites.TenantIds, Is.EqualTo(new[] { TenantB }));

        _down.Clear();
        Assert.That(sites.SiteIds, Has.Count.EqualTo(1), "not on every read");
        _time.Advance(IsolatedSiteRegistry.RetryInterval);
        Assert.That(sites.SiteIds, Has.Count.EqualTo(3));

        _down.Add("a");
        sites.Invalidate();
        Assert.That(sites.SiteIds, Has.Count.EqualTo(3), "its last known sites");
    }

    [Test]
    public void NoTenantCanBeRead_ThereIsNoSite()
    {
        _down.UnionWith(["a", "b"]);
        var sites = Registry();

        Assert.That((sites.DefaultSiteId, sites.DefaultTenantId, sites.UsesHostnameKinds), Is.EqualTo(((Guid?)null, (Guid?)null, false)));
    }

    [Test]
    public void ItReadsAgain_WhenStaleOrInvalidated()
    {
        var sites = Registry();
        _ = sites.SiteIds;
        var once = _opened;
        _ = sites.SiteIds;
        Assert.That(_opened, Is.EqualTo(once));

        sites.Invalidate();
        _ = sites.SiteIds;
        Assert.That(_opened, Is.EqualTo(once + 2));
        _time.Advance(IsolatedSiteRegistry.TimeToLive);
        _ = sites.SiteIds;
        Assert.That(_opened, Is.EqualTo(once + 4));
    }

    [Test]
    public void OnPostgres_AnUnreachableDatabase_LeavesNoSite()
    {
        _options.Tenants = [new() { TenantId = TenantA, ConnectionString = "Host=127.0.0.1;Port=1;Timeout=1" }];

        Assert.That(new IsolatedSiteRegistry(Options.Create(_options)).SiteIds, Is.Empty);
    }
}
