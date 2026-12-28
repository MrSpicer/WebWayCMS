using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

using NSubstitute;
using NSubstitute.ExceptionExtensions;

using NUnit.Framework;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Logging;
using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Data.Services.Tenancy;
using WebWayCMS.Data.Tests;

namespace WebWayCMS.Logging.Tests;

/// <summary><see cref="EfLogEntryStore"/> with a tenant that has a database of its own beside the main one.</summary>
[TestFixture]
public class TenantLogEntryStoreTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 26, 10, 0, 0, TimeSpan.Zero);
    private static readonly Guid TenantB = Guid.NewGuid();
    private static readonly Guid TenantC = Guid.NewGuid();
    private static readonly Guid SiteB = Guid.NewGuid();

    private string _mainDb = null!;
    private string _tenantDb = null!;
    private int _tenantOpens;
    private bool _tenantDown;
    private ISiteRegistry _sites = null!;
    private TestClock _clock = null!;
    private ServiceProvider _services = null!;

    [SetUp]
    public void SetUp()
    {
        _mainDb = TestContexts.NewDb();
        _tenantDb = TestContexts.NewDb();
        _tenantOpens = 0;
        _tenantDown = false;
        _sites = Substitute.For<ISiteRegistry>();
        _sites.TenantIds.Returns([TenantDefaults.DefaultTenantId, TenantB]);
        _clock = new TestClock(T0);

        var tenant = Substitute.For<ITenantContext>();
        tenant.TenantId.Returns(_ => TenantOverrideScope.TenantId ?? TenantDefaults.DefaultTenantId);
        tenant.IsDefault.Returns(_ => (TenantOverrideScope.TenantId ?? TenantDefaults.DefaultTenantId) == TenantDefaults.DefaultTenantId);
        _services = new ServiceCollection()
            .AddSingleton(tenant)
            .AddSingleton(_sites)
            .AddSingleton(new TenantLogOutages(_clock))
            .AddScoped(_ => Open())
            .AddScoped<ILogEntryStore, EfLogEntryStore>()
            .BuildServiceProvider();
    }

    [TearDown]
    public void TearDown() => _services.Dispose();

    private LoggingDbContext Open()
    {
        if (TenantOverrideScope.TenantId != TenantB)
            return TestContexts.Logging(_mainDb);
        _tenantOpens++;
        return _tenantDown ? throw new InvalidOperationException("tenant database down") : TestContexts.Logging(_tenantDb);
    }

    private static CmsLogEntry Entry(string message, Guid? tenant = null, Guid? site = null, int minutes = 0) =>
        new(T0.AddMinutes(minutes), LogLevel.Warning, message, null, null, null, null, null, null, new Dictionary<string, string?>())
        {
            TenantId = tenant, SiteId = site
        };

    /// <summary>Runs <paramref name="run"/> on a store whose current tenant is <paramref name="tenant"/> (null: the default).</summary>
    private async Task<T> On<T>(Guid? tenant, Func<ILogEntryStore, Task<T>> run)
    {
        using var current = tenant is { } id ? TenantOverrideScope.Use(id) : null;
        using var scope = _services.CreateScope();
        return await run(scope.ServiceProvider.GetRequiredService<ILogEntryStore>());
    }

    private Task Write(params CmsLogEntry[] entries) => On(null, async store =>
    {
        await store.WriteAsync(entries);
        return true;
    });

    private static List<string> Rows(string db)
    {
        using var context = TestContexts.Logging(db);
        return context.Set<LogEntryDTO>().AsNoTracking().OrderBy(r => r.Id).Select(r => r.Message).ToList();
    }

    private static async Task Seed(string db, params CmsLogEntry[] entries)
    {
        using var context = TestContexts.Logging(db);
        await new EfLogEntryStore(context).WriteAsync(entries);
    }

    [Test]
    public async Task WriteAsync_PutsATenantsEntriesInItsOwnDatabase_AndTheRestInTheMainOne()
    {
        await Write(Entry("host"), Entry("default", TenantDefaults.DefaultTenantId), Entry("b1", TenantB, SiteB), Entry("b2", TenantB));

        Assert.Multiple(() =>
        {
            Assert.That(Rows(_mainDb), Is.EqualTo(new[] { "host", "default" }));
            Assert.That(Rows(_tenantDb), Is.EqualTo(new[] { "b1", "b2" }));
        });
    }

    [Test]
    public async Task WriteAsync_TenantThatIsNotActive_IsKeptInTheMainDatabase_WithoutOpeningItsOwn()
    {
        _sites.TenantIds.Returns([TenantDefaults.DefaultTenantId]);

        await Write(Entry("b", TenantB), Entry("c", TenantC));

        Assert.Multiple(() =>
        {
            Assert.That(Rows(_mainDb), Is.EqualTo(new[] { "b", "c" }));
            Assert.That(_tenantOpens, Is.Zero);
        });
    }

    [Test]
    public async Task WriteAsync_RegistryFails_KeepsTheEntriesInTheMainDatabase()
    {
        _sites.TenantIds.Throws(new InvalidOperationException("no sites"));

        await Write(Entry("b", TenantB));

        Assert.That(Rows(_mainDb), Is.EqualTo(new[] { "b" }));
    }

    [Test]
    public async Task WriteAsync_TenantDatabaseDown_FallsBack_AndIsTriedAgainAfterAWhile()
    {
        _tenantDown = true;
        await Write(Entry("first", TenantB));
        await Write(Entry("second", TenantB));
        Assert.Multiple(() =>
        {
            Assert.That(Rows(_mainDb), Is.EqualTo(new[] { "first", "second" }));
            Assert.That(_tenantOpens, Is.EqualTo(1), "not opened again at once");
        });

        _tenantDown = false;
        _clock.Now += TenantLogOutages.RetryAfter;
        await Write(Entry("third", TenantB));

        Assert.Multiple(() =>
        {
            Assert.That(Rows(_mainDb), Is.EqualTo(new[] { "first", "second" }));
            Assert.That(Rows(_tenantDb), Is.EqualTo(new[] { "third" }));
        });
    }

    [Test]
    public async Task ListAsync_OnATenantsSite_MergesItsDatabaseWithTheMainOne_NewestFirst()
    {
        await Seed(_mainDb, Entry("host", minutes: 1), Entry("fallback", TenantB, SiteB, 3), Entry("default", TenantDefaults.DefaultTenantId, minutes: 9));
        await Seed(_tenantDb, Entry("own old", TenantB, SiteB, 0), Entry("own mid", TenantB, null, 2), Entry("own new", TenantB, SiteB, 4));

        var all = await On(TenantB, store => store.ListAsync(new LogEntryQuery()));
        var paged = await On(TenantB, store => store.ListAsync(new LogEntryQuery { Skip = 1, Take = 2 }));
        var ofSite = await On(TenantB, store => store.ListAsync(new LogEntryQuery { SiteId = SiteB }));

        Assert.Multiple(() =>
        {
            Assert.That(all.Items.Select(i => i.Entry.Message), Is.EqualTo(new[] { "own new", "fallback", "own mid", "host", "own old" }));
            Assert.That(all.Total, Is.EqualTo(5), "another tenant's entries are not listed");
            Assert.That(paged.Items.Select(i => i.Entry.Message), Is.EqualTo(new[] { "fallback", "own mid" }));
            Assert.That(paged.Total, Is.EqualTo(5));
            Assert.That(ofSite.Items.Select(i => i.Entry.Message), Is.EqualTo(new[] { "own new", "fallback", "own old" }));
        });
    }

    [Test]
    public async Task ListAsync_TenantFilter_KeepsThatTenantsEntries()
    {
        await Seed(_mainDb, Entry("host"), Entry("b", TenantB));

        var page = await On(null, store => store.ListAsync(new LogEntryQuery { TenantId = TenantB }));

        Assert.That(page.Items.Select(i => i.Entry.Message), Is.EqualTo(new[] { "b" }));
    }

    [Test]
    public async Task ListAsync_OnTheDefaultTenant_ReadsTheMainDatabaseOnly()
    {
        await Seed(_mainDb, Entry("host"));
        await Seed(_tenantDb, Entry("own", TenantB, SiteB));

        var page = await On(null, store => store.ListAsync(new LogEntryQuery()));

        Assert.Multiple(() =>
        {
            Assert.That(page.Items.Select(i => i.Entry.Message), Is.EqualTo(new[] { "host" }));
            Assert.That(_tenantOpens, Is.Zero);
        });
    }

    [Test]
    public async Task GetAsync_FindsAListedEntry_InWhicheverDatabaseItIs()
    {
        await Seed(_mainDb, Entry("host"), Entry("default", TenantDefaults.DefaultTenantId));
        await Seed(_tenantDb, Entry("own", TenantB, SiteB));
        var listed = await On(TenantB, store => store.ListAsync(new LogEntryQuery()));

        Assert.That(listed.Items.Select(i => i.Id).Distinct().Count(), Is.EqualTo(2), "ids name the database too");
        foreach (var item in listed.Items)
        {
            var found = await On(TenantB, store => store.GetAsync(item.Id));
            Assert.That((found!.Id, found.Entry.Message), Is.EqualTo((item.Id, item.Entry.Message)));
        }

        var ofDefault = (await On(null, store => store.ListAsync(new LogEntryQuery { Text = "default" }))).Items.Single().Id;
        var own = listed.Items.Single(i => i.Entry.Message == "own").Id;
        Assert.Multiple(async () =>
        {
            Assert.That(await On(TenantB, store => store.GetAsync(ofDefault)), Is.Null, "another tenant's entry");
            Assert.That(await On(null, store => store.GetAsync(own)), Is.Null, "a tenant's own entry, elsewhere");
            Assert.That(await On(TenantB, store => store.GetAsync(long.MinValue)), Is.Null);
        });
    }

    [Test]
    public async Task DeleteBeforeAsync_DeletesInTheCurrentTenantsDatabaseOnly()
    {
        await Seed(_mainDb, Entry("host"));
        await Seed(_tenantDb, Entry("own", TenantB));

        Assert.That(await On(TenantB, store => store.DeleteBeforeAsync(T0.UtcDateTime.AddDays(1))), Is.EqualTo(1));
        Assert.That(Rows(_mainDb), Is.EqualTo(new[] { "host" }));
    }

    [Test]
    public void TenantLogOutages_DefaultsToTheSystemClock()
    {
        var outages = new TenantLogOutages();
        outages.Report(TenantB);
        Assert.Multiple(() =>
        {
            Assert.That(outages.IsDown(TenantB), Is.True);
            Assert.That(outages.IsDown(TenantC), Is.False);
        });
    }

    private sealed class TestClock(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = now;

        public override DateTimeOffset GetUtcNow() => Now;
    }
}
