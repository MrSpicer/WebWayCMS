using Microsoft.EntityFrameworkCore;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Sites;

namespace WebWayCMS.Data.Tests;

[TestFixture]
public class SiteServiceTests
{
    private static readonly Guid Declared = Guid.Parse("517e0000-0000-4000-8000-000000000001");

    private string _db = null!;
    private ISiteRegistry _registry = null!;

    [SetUp]
    public void SetUp()
    {
        _db = TestContexts.NewDb();
        _registry = Substitute.For<ISiteRegistry>();
    }

    private SiteService NewService(CmsDbContext? ctx = null) => new(ctx ?? TestContexts.Cms(_db), _registry);

    private static SiteDefinition Declaration(Guid id, string? name = "Seeded", params string[] hostnames)
        => new(id, name, hostnames, "seed.json");

    private static SiteDefinition WithCultures(SiteDefinition site, params SiteCultureDefinition[] cultures)
        => site with { Cultures = cultures };

    private async Task<SiteDTO> StoredAsync(Guid id)
    {
        await using var ctx = TestContexts.Cms(_db);
        return await ctx.Set<SiteDTO>().Include(s => s.Hostnames).SingleAsync(s => s.Id == id);
    }

    private async Task AddSiteAsync(Guid id, string name, bool isDefault, params string[] hostnames)
    {
        await using var ctx = TestContexts.Cms(_db);
        ctx.Set<SiteDTO>().Add(new SiteDTO
        {
            Id = id,
            Name = name,
            IsDefault = isDefault,
            Hostnames = hostnames.Select((h, i) => new SiteHostnameDTO { Id = Guid.NewGuid(), SiteId = id, Hostname = h, IsPrimary = i == 0 }).ToList()
        });
        await ctx.SaveChangesAsync();
    }

    [Test]
    public void Constructor_NullArguments_Throw()
    {
        Assert.Multiple(() =>
        {
            Assert.That(() => new SiteService(null!, _registry), Throws.ArgumentNullException);
            Assert.That(() => new SiteService(TestContexts.Cms(_db), null!), Throws.ArgumentNullException);
        });
    }

    [Test]
    public void EnsureDefaultSite_NullDeclarations_Throws()
        => Assert.That(async () => await NewService().EnsureDefaultSiteAsync(null!), Throws.ArgumentNullException);

    [Test]
    public async Task EnsureDefaultSite_NothingDeclared_GeneratesOne()
    {
        var id = await NewService().EnsureDefaultSiteAsync([]);

        var site = await StoredAsync(id);
        Assert.Multiple(() =>
        {
            Assert.That(id, Is.Not.EqualTo(Guid.Empty));
            Assert.That(site.Name, Is.EqualTo(SiteService.GeneratedSiteName));
            Assert.That(site.IsDefault, Is.True);
            Assert.That(site.Hostnames, Is.Empty);
        });
        _registry.Received(1).SetDefaultSite(id);
    }

    [Test]
    public async Task EnsureDefaultSite_Declared_CreatesItUnderTheDeclaredId()
    {
        var id = await NewService().EnsureDefaultSiteAsync([Declaration(Declared, "  My Site  ", "WWW.Example.com", "localhost")]);

        var site = await StoredAsync(Declared);
        Assert.Multiple(() =>
        {
            Assert.That(id, Is.EqualTo(Declared));
            Assert.That(site.Name, Is.EqualTo("My Site"));
            Assert.That(site.Hostnames.Single(h => h.IsPrimary).Hostname, Is.EqualTo("www.example.com"));
            Assert.That(site.Hostnames.Select(h => h.Hostname), Is.EquivalentTo(new[] { "www.example.com", "localhost" }));
        });
    }

    [Test]
    public async Task EnsureDefaultSite_DeclaredWithoutAName_IsNamedDefaultSite()
    {
        await NewService().EnsureDefaultSiteAsync([Declaration(Declared, " ")]);

        Assert.That((await StoredAsync(Declared)).Name, Is.EqualTo(SiteService.GeneratedSiteName));
    }

    [Test]
    public async Task EnsureDefaultSite_EmptyDeclaredId_IsIgnored()
    {
        var id = await NewService().EnsureDefaultSiteAsync([Declaration(Guid.Empty)]);

        Assert.That((await StoredAsync(id)).Name, Is.EqualTo(SiteService.GeneratedSiteName));
    }

    [Test]
    public async Task EnsureDefaultSite_SeveralDeclared_TheFirstWins()
    {
        var other = Guid.NewGuid();

        var id = await NewService().EnsureDefaultSiteAsync([Declaration(Declared), Declaration(other), Declaration(Declared)]);

        await using var ctx = TestContexts.Cms(_db);
        Assert.Multiple(async () =>
        {
            Assert.That(id, Is.EqualTo(Declared));
            Assert.That(await ctx.Set<SiteDTO>().CountAsync(), Is.EqualTo(1));
        });
    }

    [Test]
    public async Task EnsureDefaultSite_ExistingDefaultWithTheDeclaredId_SyncsNameAndHostnames()
    {
        await AddSiteAsync(Declared, "Old", isDefault: true, "old.example.com");

        var id = await NewService().EnsureDefaultSiteAsync([Declaration(Declared, "New", "b.example.com", "a.example.com", "c.example.com")]);

        var site = await StoredAsync(Declared);
        Assert.Multiple(() =>
        {
            Assert.That(id, Is.EqualTo(Declared));
            Assert.That(site.Name, Is.EqualTo("New"));
            Assert.That(site.Hostnames.OrderByDescending(h => h.IsPrimary).ThenBy(h => h.Hostname).Select(h => h.Hostname),
                Is.EqualTo(new[] { "b.example.com", "a.example.com", "c.example.com" }));
        });
    }

    [Test]
    public async Task EnsureDefaultSite_ExistingDefaultAlreadyInSync_ChangesNothing()
    {
        await AddSiteAsync(Declared, "Same", isDefault: true, "a.example.com");
        var before = await StoredAsync(Declared);

        await NewService().EnsureDefaultSiteAsync([Declaration(Declared, "Same", "A.example.com", "a.example.com")]);

        var after = await StoredAsync(Declared);
        Assert.Multiple(() =>
        {
            Assert.That(after.Name, Is.EqualTo("Same"));
            Assert.That(after.Hostnames.Single().Id, Is.EqualTo(before.Hostnames.Single().Id));
        });
    }

    [Test]
    public async Task EnsureDefaultSite_DeclarationWithoutAName_KeepsTheExistingName()
    {
        await AddSiteAsync(Declared, "Kept", isDefault: true);

        await NewService().EnsureDefaultSiteAsync([Declaration(Declared, null)]);

        Assert.That((await StoredAsync(Declared)).Name, Is.EqualTo("Kept"));
    }

    [Test]
    public async Task EnsureDefaultSite_ExistingDefaultWithAnotherId_IsKeptUnchanged()
    {
        var existing = Guid.NewGuid();
        await AddSiteAsync(existing, "Existing", isDefault: true);

        var id = await NewService().EnsureDefaultSiteAsync([Declaration(Declared, "Seeded", "x.example.com")]);

        await using var ctx = TestContexts.Cms(_db);
        Assert.Multiple(async () =>
        {
            Assert.That(id, Is.EqualTo(existing));
            Assert.That((await StoredAsync(existing)).Name, Is.EqualTo("Existing"));
            Assert.That(await ctx.Set<SiteDTO>().CountAsync(), Is.EqualTo(1));
        });
        _registry.Received(1).SetDefaultSite(existing);
    }

    [Test]
    public async Task EnsureDefaultSite_ExistingDefaultAndNothingDeclared_IsReturned()
    {
        var existing = Guid.NewGuid();
        await AddSiteAsync(existing, "Existing", isDefault: true);

        Assert.That(await NewService().EnsureDefaultSiteAsync([]), Is.EqualTo(existing));
    }

    [Test]
    public async Task EnsureDefaultSite_DeclaredSiteExistsButIsNotDefault_BecomesTheDefault()
    {
        await AddSiteAsync(Declared, "Demoted", isDefault: false);

        var id = await NewService().EnsureDefaultSiteAsync([Declaration(Declared, "Demoted")]);

        Assert.Multiple(async () =>
        {
            Assert.That(id, Is.EqualTo(Declared));
            Assert.That((await StoredAsync(Declared)).IsDefault, Is.True);
        });
    }

    [Test]
    public async Task EnsureDefaultSite_InvalidAndTakenHostnames_AreSkipped()
    {
        await AddSiteAsync(Guid.NewGuid(), "Other", isDefault: false, "taken.example.com");

        await NewService().EnsureDefaultSiteAsync([Declaration(Declared, "Mine", "https://bad", "taken.example.com", "mine.example.com")]);

        Assert.That((await StoredAsync(Declared)).Hostnames.Select(h => (h.Hostname, h.IsPrimary)),
            Is.EqualTo(new[] { ("mine.example.com", true) }));
    }

    [Test]
    public async Task EnsureDefaultSite_AnotherHostCreatesItFirst_ReturnsTheWinner()
    {
        var winner = Guid.NewGuid();
        await using var ctx = TestContexts.Cms(_db, new RacingSaveInterceptor(() => AddSiteAsync(winner, "Winner", isDefault: true)));

        var id = await NewService(ctx).EnsureDefaultSiteAsync([]);

        Assert.That(id, Is.EqualTo(winner));
        _registry.Received(1).SetDefaultSite(winner);
    }

    [Test]
    public async Task EnsureDefaultSite_SaveFailsWithNoWinner_Throws()
    {
        await using var ctx = TestContexts.Cms(_db, new RacingSaveInterceptor());

        Assert.That(async () => await NewService(ctx).EnsureDefaultSiteAsync([]),
            Throws.InvalidOperationException.With.InnerException.TypeOf<DbUpdateException>());
    }

    [Test]
    public async Task ListAsync_DefaultFirstThenByName_WithHostnamesPrimaryFirst()
    {
        await AddSiteAsync(Guid.NewGuid(), "Zeta", isDefault: false);
        await AddSiteAsync(Declared, "Main", isDefault: true, "www.example.com", "a.example.com");
        await AddSiteAsync(Guid.NewGuid(), "Alpha", isDefault: false);

        var sites = await NewService().ListAsync();

        Assert.Multiple(() =>
        {
            Assert.That(sites.Select(s => s.Name), Is.EqualTo(new[] { "Main", "Alpha", "Zeta" }));
            Assert.That(sites[0].IsDefault, Is.True);
            Assert.That(sites[0].Hostnames, Is.EqualTo(new[] { "www.example.com", "a.example.com" }));
        });
    }

    [Test]
    public async Task GetAsync_FoundAndMissing()
    {
        await AddSiteAsync(Declared, "Main", isDefault: true);

        Assert.Multiple(async () =>
        {
            Assert.That((await NewService().GetAsync(Declared))?.Name, Is.EqualTo("Main"));
            Assert.That(await NewService().GetAsync(Guid.NewGuid()), Is.Null);
        });
    }

    [Test]
    public async Task SetDefaultPageLayoutAsync_SetsChangesAndClearsTheSitesDefault()
    {
        var site = Guid.NewGuid();
        var layout = Guid.NewGuid();
        await AddSiteAsync(site, "Site", isDefault: true);

        var set = await NewService().SetDefaultPageLayoutAsync(site, layout);
        var unchanged = await NewService().SetDefaultPageLayoutAsync(site, layout);
        var users = await NewService().GetSitesUsingDefaultPageLayoutAsync(layout);
        var afterSet = (await StoredAsync(site)).DefaultPageLayoutNodeId;
        var cleared = await NewService().SetDefaultPageLayoutAsync(site, null);

        Assert.Multiple(async () =>
        {
            Assert.That(set && unchanged && cleared, Is.True);
            Assert.That(afterSet, Is.EqualTo(layout));
            Assert.That(users, Is.EqualTo(new[] { site }));
            Assert.That((await StoredAsync(site)).DefaultPageLayoutNodeId, Is.Null);
            Assert.That(await NewService().GetSitesUsingDefaultPageLayoutAsync(layout), Is.Empty);
        });
    }

    [Test]
    public async Task SetDefaultPageLayoutAsync_UnknownSite_ReturnsFalse()
    {
        Assert.That(await NewService().SetDefaultPageLayoutAsync(Guid.NewGuid(), Guid.NewGuid()), Is.False);
    }

    private async Task<List<SiteCultureDTO>> StoredCulturesAsync(Guid siteId)
    {
        await using var ctx = TestContexts.Cms(_db);
        return await ctx.Set<SiteCultureDTO>()
            .Where(c => c.SiteId == siteId)
            .OrderByDescending(c => c.IsDefault)
            .ThenBy(c => c.Order)
            .ToListAsync();
    }

    [Test]
    public async Task EnsureDefaultSite_DeclaredCultures_AreNormalizedAndTheDefaultIsMarked()
    {
        await NewService().EnsureDefaultSiteAsync([WithCultures(Declaration(Declared),
            new SiteCultureDefinition(" EN-US ", true),
            new SiteCultureDefinition("fr-ca", false))]);

        var cultures = await StoredCulturesAsync(Declared);
        Assert.Multiple(() =>
        {
            Assert.That(cultures.Select(c => (c.Culture, c.IsDefault, c.Order)), Is.EqualTo(new[]
            {
                ("en-us", true, 0),
                ("fr-ca", false, 1)
            }));
        });
    }

    [Test]
    public async Task EnsureDefaultSite_CultureWithoutADefault_MakesTheFirstTheDefault()
    {
        await NewService().EnsureDefaultSiteAsync([WithCultures(Declaration(Declared),
            new SiteCultureDefinition("de", false),
            new SiteCultureDefinition("fr", false))]);

        Assert.That((await StoredCulturesAsync(Declared)).Single(c => c.IsDefault).Culture, Is.EqualTo("de"));
    }

    [Test]
    public async Task EnsureDefaultSite_InvalidCultures_AreSkipped()
    {
        await NewService().EnsureDefaultSiteAsync([WithCultures(Declaration(Declared),
            new SiteCultureDefinition("not a tag", false),
            new SiteCultureDefinition("en-us", true))]);

        Assert.That((await StoredCulturesAsync(Declared)).Select(c => c.Culture), Is.EqualTo(new[] { "en-us" }));
    }

    [Test]
    public async Task EnsureDefaultSite_NewCultureCollidingWithARouteFirstSegment_IsSkipped()
    {
        await using (var ctx = TestContexts.Cms(_db))
        {
            ctx.Set<CMSRouteDTO>().Add(new CMSRouteDTO
            {
                Id = Guid.NewGuid(),
                Pattern = "/fr/page",
                SiteId = Declared,
                Culture = string.Empty
            });
            await ctx.SaveChangesAsync();
        }

        await NewService().EnsureDefaultSiteAsync([WithCultures(Declaration(Declared),
            new SiteCultureDefinition("en-us", true),
            new SiteCultureDefinition("fr", false))]);

        Assert.That((await StoredCulturesAsync(Declared)).Select(c => c.Culture), Is.EqualTo(new[] { "en-us" }));
    }

    [Test]
    public async Task EnsureDefaultSite_ChangingTheDefaultCulture_IsRefusedAndTheExistingDefaultIsKept()
    {
        await NewService().EnsureDefaultSiteAsync([WithCultures(Declaration(Declared),
            new SiteCultureDefinition("en-us", true),
            new SiteCultureDefinition("fr", false))]);

        await NewService().EnsureDefaultSiteAsync([WithCultures(Declaration(Declared),
            new SiteCultureDefinition("fr", true),
            new SiteCultureDefinition("en-us", false))]);

        var cultures = await StoredCulturesAsync(Declared);
        Assert.Multiple(() =>
        {
            Assert.That(cultures.Single(c => c.IsDefault).Culture, Is.EqualTo("en-us"));
            Assert.That(cultures.Single(c => c.Culture == "en-us").IsDefault, Is.True);
            Assert.That(cultures.Single(c => c.Culture == "fr").IsDefault, Is.False);
        });
    }

    [Test]
    public async Task EnsureDefaultSite_ChangingTheDefaultCultureToANewCulture_KeepsTheDefaultAndEnablesItAsAPrefix()
    {
        await NewService().EnsureDefaultSiteAsync([WithCultures(Declaration(Declared),
            new SiteCultureDefinition("en-us", true))]);

        await NewService().EnsureDefaultSiteAsync([WithCultures(Declaration(Declared),
            new SiteCultureDefinition("de", true))]);

        var cultures = await StoredCulturesAsync(Declared);
        Assert.Multiple(() =>
        {
            Assert.That(cultures.Single(c => c.IsDefault).Culture, Is.EqualTo("en-us"));
            Assert.That(cultures.Single(c => c.Culture == "de").IsDefault, Is.False);
        });
    }

    [Test]
    public async Task EnsureDefaultSite_CulturesNotDeclared_KeepsTheExistingOnes()
    {
        await NewService().EnsureDefaultSiteAsync([WithCultures(Declaration(Declared, "Seeded"),
            new SiteCultureDefinition("en-us", true),
            new SiteCultureDefinition("fr", false))]);

        await NewService().EnsureDefaultSiteAsync([Declaration(Declared, "Renamed")]);

        Assert.That((await StoredCulturesAsync(Declared)).Select(c => c.Culture), Is.EqualTo(new[] { "en-us", "fr" }));
    }

    [Test]
    public async Task EnsureDefaultSite_DeclaredPublicFlags_AreStored()
    {
        await NewService().EnsureDefaultSiteAsync([WithCultures(Declaration(Declared),
            new SiteCultureDefinition("en-us", true),
            new SiteCultureDefinition("fr", false, IsPublic: false))]);

        Assert.That((await StoredCulturesAsync(Declared)).Select(c => (c.Culture, c.IsPublic)), Is.EqualTo(new[]
        {
            ("en-us", true),
            ("fr", false)
        }));
    }

    [Test]
    public async Task EnsureDefaultSite_DefaultCultureDeclaredAdminOnly_IsStillPublic()
    {
        await NewService().EnsureDefaultSiteAsync([WithCultures(Declaration(Declared),
            new SiteCultureDefinition("en-us", true, IsPublic: false))]);

        Assert.That((await StoredCulturesAsync(Declared)).Single(c => c.IsDefault).IsPublic, Is.True);
    }

    [Test]
    public async Task EnsureDefaultSite_CultureNoLongerDeclared_KeepsItsPublicFlag()
    {
        await NewService().EnsureDefaultSiteAsync([WithCultures(Declaration(Declared),
            new SiteCultureDefinition("en-us", true),
            new SiteCultureDefinition("fr", false, IsPublic: false))]);

        await NewService().EnsureDefaultSiteAsync([Declaration(Declared)]);

        Assert.That((await StoredCulturesAsync(Declared)).Single(c => c.Culture == "fr").IsPublic, Is.False);
    }

    [Test]
    public async Task EnsureDefaultSite_ReDeclaredWithoutTheFlag_IsPublicAgain()
    {
        await NewService().EnsureDefaultSiteAsync([WithCultures(Declaration(Declared),
            new SiteCultureDefinition("en-us", true),
            new SiteCultureDefinition("fr", false, IsPublic: false))]);

        await NewService().EnsureDefaultSiteAsync([WithCultures(Declaration(Declared),
            new SiteCultureDefinition("en-us", true),
            new SiteCultureDefinition("fr", false))]);

        Assert.That((await StoredCulturesAsync(Declared)).Single(c => c.Culture == "fr").IsPublic, Is.True);
    }
}
