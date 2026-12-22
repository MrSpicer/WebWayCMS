using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Hooks;
using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Data.Services.Tenancy;

namespace WebWayCMS.Data.Tests;

/// <summary>What the site service keeps in, reads from and removes from the database of a site's own tenant.</summary>
[TestFixture]
public class SiteServiceTenantDatabaseTests
{
    private static readonly Guid Tenant = Guid.NewGuid();
    private static readonly Guid Site = Guid.NewGuid();
    private static readonly Guid MainSite = Guid.NewGuid();

    private string _tenantDb = null!;
    private string _mainDb = null!;
    private bool _tenantDown;
    private ServiceProvider _provider = null!;
    private CatalogDbContext _catalog = null!;
    private ITenantMirror _mirror = null!;
    private ISitePreparer _preparer = null!;
    private IContentVersionDeletionHook _hook = null!;

    [SetUp]
    public async Task SetUp()
    {
        var catalogDb = TestContexts.NewDb();
        (_tenantDb, _mainDb, _tenantDown) = (TestContexts.NewDb(), TestContexts.NewDb(), false);
        _hook = Substitute.For<IContentVersionDeletionHook>();
        var services = new ServiceCollection();
        services.AddDbContext<CatalogDbContext>(o => o.UseInMemoryDatabase(catalogDb));
        services.AddScoped(_ => TenantOverrideScope.TenantId != Tenant ? TestContexts.Cms(_mainDb)
            : _tenantDown ? throw new InvalidOperationException("down") : TestContexts.Cms(_tenantDb));
        services.AddScoped(_ => new ContentStoreHooks([], [_hook]));
        _provider = services.BuildServiceProvider();
        _catalog = _provider.CreateScope().ServiceProvider.GetRequiredService<CatalogDbContext>();
        _mirror = Substitute.For<ITenantMirror>();
        _preparer = Substitute.For<ISitePreparer>();
        _catalog.Tenants.Add(new TenantDTO { Id = Tenant, Name = "B", ConnectionString = "Host=tenant", State = TenantState.Active });
        _catalog.Sites.AddRange(
            new SiteDTO { Id = Site, TenantId = Tenant, Name = "B" },
            new SiteDTO { Id = MainSite, TenantId = TenantDefaults.DefaultTenantId, Name = "A", IsDefault = true });
        await _catalog.SaveChangesAsync();
        await InAsync(_tenantDb, c => c.Set<SiteDTO>().Add(new SiteDTO { Id = Site, TenantId = Tenant, Name = "B" }));
    }

    [TearDown]
    public void TearDown()
    {
        _catalog.Dispose();
        _provider.Dispose();
    }

    private SiteService Service(string? requestDb = null)
        => new(_catalog, Substitute.For<ISiteRegistry>(), TestContexts.Cms(requestDb ?? _mainDb), null, _mirror,
            _provider.GetRequiredService<IServiceScopeFactory>(), _preparer);

    private static async Task InAsync(string db, Action<CmsDbContext> change)
    {
        await using var context = TestContexts.Cms(db);
        change(context);
        await context.SaveChangesAsync();
    }

    [Test]
    public async Task DefaultPageLayout_IsKeptInTheTenantsDatabase()
    {
        var layout = Guid.NewGuid();

        var set = await Service().SetDefaultPageLayoutAsync(Site, layout);

        Assert.Multiple(async () =>
        {
            Assert.That(set, Is.True);
            Assert.That((await Service().GetAsync(Site))!.DefaultPageLayoutNodeId, Is.EqualTo(layout));
            Assert.That((await Service().ListAsync()).Select(s => s.DefaultPageLayoutNodeId), Is.EqualTo(new Guid?[] { null, layout }));
            Assert.That(await Service(_tenantDb).GetSitesUsingDefaultPageLayoutAsync(layout), Is.EqualTo(new[] { Site }));
            Assert.That(await _catalog.Sites.AsNoTracking().AnyAsync(s => s.DefaultPageLayoutNodeId != null), Is.False,
                "the catalog's row would name a node of another database");
        });
    }

    [Test]
    public async Task DefaultPageLayout_NotCopiedYetOrDown_IsUnknown()
    {
        var other = Guid.NewGuid();
        _catalog.Sites.Add(new SiteDTO { Id = other, TenantId = Tenant, Name = "C" });
        await _catalog.SaveChangesAsync();
        Assert.That(await Service().SetDefaultPageLayoutAsync(other, Guid.NewGuid()), Is.False);

        _tenantDown = true;
        Assert.That((await Service().ListAsync()).Select(s => s.Name), Is.EqualTo(new[] { "A", "B", "C" }), "the sites are listed all the same");
    }

    [TestCase(false, ExpectedResult = new[] { "en-us", "de" })]
    [TestCase(true, ExpectedResult = new[] { "en-us" })]
    public async Task<IEnumerable<string>> NewLanguage_IsCheckedAgainstTheTenantsOwnRoutes(bool tenantDown)
    {
        await InAsync(_tenantDb, c => c.Set<CMSRouteDTO>().Add(new CMSRouteDTO { Id = Guid.NewGuid(), SiteId = Site, Pattern = "/fr/about" }));
        await InAsync(_mainDb, c => c.Set<CMSRouteDTO>().Add(new CMSRouteDTO { Id = Guid.NewGuid(), SiteId = Site, Pattern = "/de/not-this-database" }));
        _tenantDown = tenantDown;

        await Service().EnsureSitesAsync([new SiteDefinition(Site, "B", [], "mcp") { Cultures = [new("en-us", true), new("fr", false), new("de", false)] }]);

        return (await Service().GetAsync(Site))!.Cultures!.Select(c => c.Culture);
    }

    [Test]
    public async Task NewLanguage_ATenantWithoutADatabase_HasNoRoutes()
    {
        _tenantDown = true;
        _catalog.Tenants.Single().ConnectionString = null;
        await _catalog.SaveChangesAsync();

        await Service().EnsureSitesAsync([new SiteDefinition(Site, "B", [], "mcp") { Cultures = [new("en-us", true), new("fr", false)] }]);

        Assert.That((await Service().GetAsync(Site))!.Cultures, Has.Count.EqualTo(2));
    }

    [Test]
    public async Task EnsureSitesAsync_ADeclarationWithoutATenant_MirrorsTheSitesOwn()
    {
        await Service().EnsureSitesAsync([new SiteDefinition(Site, "Renamed", ["b.example.com"], "mcp")]);

        await _mirror.Received(1).TryMirrorAsync(Tenant, Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task CreateAsync_PreparesTheSite_AfterItIsMirrored()
    {
        var id = Guid.NewGuid();

        var created = await Service().CreateAsync(new SiteDefinition(id, "New", [], "mcp") { TenantId = Tenant });

        Assert.That(created!.Id, Is.EqualTo(id));
        Received.InOrder(() =>
        {
            _mirror.TryMirrorAsync(Tenant, Arg.Any<CancellationToken>());
            _preparer.PrepareAsync(Arg.Is<IReadOnlyCollection<Guid>>(s => s.Single() == id), false, Arg.Any<CancellationToken>());
        });
    }

    private async Task<(Guid Live, Guid Version)> AddContentAsync(bool live)
    {
        var (node, version, layout) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        await InAsync(_tenantDb, c =>
        {
            c.Set<ContentNode>().AddRange(
                new ContentNode { Id = node, SiteId = Site, ContentTypeKey = "articles", IsDeleted = !live },
                new ContentNode { Id = layout, SiteId = Site, ContentTypeKey = "pagelayouts", IsDeleted = !live },
                new ContentNode { Id = Guid.NewGuid(), SiteId = Guid.NewGuid(), ContentTypeKey = "articles" });
            c.Set<ContentVersion>().Add(new ContentVersion { Id = version, NodeId = node, VersionNumber = 1 });
            c.Set<CMSRouteDTO>().Add(new CMSRouteDTO { Id = Guid.NewGuid(), SiteId = Site, Pattern = "/a" });
            c.Set<ContentSeedRecordDTO>().Add(new ContentSeedRecordDTO { SiteId = Site, SeedId = Guid.NewGuid(), NodeId = node, ContentTypeKey = "articles" });
            c.Set<RecycleBinEntryDTO>().Add(new RecycleBinEntryDTO { Id = Guid.NewGuid(), SiteId = Site, NodeId = node, ContentTypeKey = "articles", Title = "A" });
            c.Set<SiteDTO>().Single(s => s.Id == Site).DefaultPageLayoutNodeId = layout;
        });
        return (node, version);
    }

    private async Task AssertOnlyTheOtherSitesContentIsLeftAsync()
    {
        await using var tenant = TestContexts.Cms(_tenantDb);
        Assert.Multiple(() =>
        {
            Assert.That(tenant.Set<ContentNode>().Count(), Is.EqualTo(1));
            Assert.That(tenant.Set<CMSRouteDTO>().Any() || tenant.Set<ContentSeedRecordDTO>().Any(), Is.False);
            Assert.That(tenant.Set<RecycleBinEntryDTO>().Any(), Is.False);
            Assert.That(tenant.Set<SiteDTO>().Single().DefaultPageLayoutNodeId, Is.Null);
        });
    }

    [Test]
    public async Task DeleteAsync_WithItsContent_RemovesEverythingOfTheSite()
    {
        var (_, version) = await AddContentAsync(live: true);
        _catalog.SiteSettings.AddRange(
            new SiteSettingDTO { Id = Guid.NewGuid(), Scope = SiteSettingScope.Site, ScopeId = Site, Key = "Smtp:Host", Value = "b" },
            new SiteSettingDTO { Id = Guid.NewGuid(), Scope = SiteSettingScope.Site, ScopeId = MainSite, Key = "Smtp:Host", Value = "a" });
        await _catalog.SaveChangesAsync();

        Assert.That((await Service().DeleteAsync(Site)).ErrorMessage, Is.EqualTo(SiteService.HasContentMessage));
        Assert.That((await Service().DeleteAsync(Site, deleteContent: true)).Success, Is.True);

        await AssertOnlyTheOtherSitesContentIsLeftAsync();
        await _hook.Received(1).DeletingAsync(Arg.Is<IReadOnlyCollection<Guid>>(v => v.Single() == version), Arg.Any<CancellationToken>());
        Assert.That(_catalog.SiteSettings.Select(s => s.ScopeId), Is.EqualTo(new[] { MainSite }));
        Assert.That(_catalog.Sites.Select(s => s.Id), Is.EqualTo(new[] { MainSite }));
    }

    [Test]
    public async Task DeleteAsync_OnlyDeletedItemsAreLeft_RemovesThemWithTheSite()
    {
        await AddContentAsync(live: false);

        Assert.That((await Service().DeleteAsync(Site)).Success, Is.True);

        await AssertOnlyTheOtherSitesContentIsLeftAsync();
    }

    [Test]
    public async Task DeleteAsync_WithItsContent_TheDatabaseIsDown_KeepsTheSite()
    {
        _tenantDown = true;

        Assert.That(await Service().DeleteAsync(Site, deleteContent: true), Is.EqualTo((false, SiteService.DeleteContentFailedMessage)));
        Assert.That(await _catalog.Sites.CountAsync(), Is.EqualTo(2));
    }
}
