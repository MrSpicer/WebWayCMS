using Microsoft.EntityFrameworkCore;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Data.Services.Tenancy;
using WebWayCMS.Data.Services.Themes;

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

    private SiteService NewService(CmsDbContext? ctx = null, IThemeCatalog? themes = null)
        => new(ctx ?? TestContexts.Cms(_db), _registry, themes: themes);

    private static IThemeCatalog Catalog(params InstalledTheme[] themes) => new ThemeCatalog(themes);

    private static InstalledTheme Theme(string name, params string[] supports)
        => new(new ThemeManifest { Name = name, Title = name, Supports = supports.ToList() }, name);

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
    public void EnsureSites_NullDeclarations_Throws()
        => Assert.That(async () => await NewService().EnsureSitesAsync(null!), Throws.ArgumentNullException);

    [Test]
    public async Task EnsureSites_NothingDeclared_GeneratesOne()
    {
        var id = await NewService().EnsureSitesAsync([]);

        var site = await StoredAsync(id);
        Assert.Multiple(() =>
        {
            Assert.That(id, Is.Not.EqualTo(Guid.Empty));
            Assert.That(site.Name, Is.EqualTo(SiteService.GeneratedSiteName));
            Assert.That(site.IsDefault, Is.True);
            Assert.That(site.Hostnames, Is.Empty);
        });
        _registry.Received(1).Invalidate();
    }

    [Test]
    public async Task EnsureSites_Declared_CreatesItUnderTheDeclaredId()
    {
        var id = await NewService().EnsureSitesAsync([Declaration(Declared, "  My Site  ", "WWW.Example.com", "localhost")]);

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
    public async Task EnsureSites_DeclaredWithoutAName_IsNamedDefaultSite()
    {
        await NewService().EnsureSitesAsync([Declaration(Declared, " ")]);

        Assert.That((await StoredAsync(Declared)).Name, Is.EqualTo(SiteService.GeneratedSiteName));
    }

    [Test]
    public async Task EnsureSites_EmptyDeclaredId_IsIgnored()
    {
        var id = await NewService().EnsureSitesAsync([Declaration(Guid.Empty)]);

        Assert.That((await StoredAsync(id)).Name, Is.EqualTo(SiteService.GeneratedSiteName));
    }

    [Test]
    public async Task EnsureSites_SeveralDeclared_TheFirstIsTheDefaultAndTheRestAreCreated()
    {
        var other = Guid.NewGuid();

        var id = await NewService().EnsureSitesAsync([Declaration(Declared), Declaration(other, "Other", "other.example.com"), Declaration(Declared)]);

        await using var ctx = TestContexts.Cms(_db);
        var stored = await StoredAsync(other);
        Assert.Multiple(async () =>
        {
            Assert.That(id, Is.EqualTo(Declared));
            Assert.That(await ctx.Set<SiteDTO>().CountAsync(), Is.EqualTo(2));
            Assert.That((await StoredAsync(Declared)).IsDefault, Is.True);
            Assert.That(stored.IsDefault, Is.False);
            Assert.That(stored.Name, Is.EqualTo("Other"));
            Assert.That(stored.Hostnames.Single().Hostname, Is.EqualTo("other.example.com"));
        });
    }

    [Test]
    public async Task EnsureSites_OneMarkedDefault_IsTheDefaultSite()
    {
        var marked = Guid.NewGuid();

        var id = await NewService().EnsureSitesAsync([Declaration(Declared), Declaration(marked) with { IsDefault = true }]);

        Assert.Multiple(async () =>
        {
            Assert.That(id, Is.EqualTo(marked));
            Assert.That((await StoredAsync(Declared)).IsDefault, Is.False);
        });
    }

    [Test]
    public async Task EnsureSites_AnotherSiteMarkedDefaultLater_TheExistingDefaultIsKept()
    {
        var other = Guid.NewGuid();
        await NewService().EnsureSitesAsync([Declaration(Declared)]);

        var id = await NewService().EnsureSitesAsync([Declaration(Declared, "Renamed"), Declaration(other, " ") with { IsDefault = true }]);

        Assert.Multiple(async () =>
        {
            Assert.That(id, Is.EqualTo(Declared));
            Assert.That((await StoredAsync(Declared)).Name, Is.EqualTo("Renamed"));
            Assert.That((await StoredAsync(other)).IsDefault, Is.False);
            Assert.That((await StoredAsync(other)).Name, Is.EqualTo(SiteService.UnnamedSiteName));
        });
    }

    [Test]
    public async Task EnsureSites_ExistingDefaultUnnamedByTheSeed_OtherDeclaredSitesAreStillCreated()
    {
        var existing = Guid.NewGuid();
        var other = Guid.NewGuid();
        await AddSiteAsync(existing, "Existing", isDefault: true);

        await NewService().EnsureSitesAsync([Declaration(Declared), Declaration(other)]);

        await using var ctx = TestContexts.Cms(_db);
        Assert.That(await ctx.Set<SiteDTO>().Select(s => s.Id).ToListAsync(), Is.EquivalentTo(new[] { existing, other }));
    }

    [Test]
    public async Task EnsureSites_SiteWithAnotherDefaultLanguage_IsSkipped()
    {
        var other = Guid.NewGuid();

        await NewService().EnsureSitesAsync([
            WithCultures(Declaration(Declared), new SiteCultureDefinition("en-us", true)),
            WithCultures(Declaration(other), new SiteCultureDefinition("en-us", false), new SiteCultureDefinition("fr", true))]);

        await using var ctx = TestContexts.Cms(_db);
        Assert.That(await ctx.Set<SiteDTO>().Select(s => s.Id).ToListAsync(), Is.EqualTo(new[] { Declared }));
    }

    [Test]
    public async Task EnsureSites_EverySiteKeepsItsOwnLanguages()
    {
        var other = Guid.NewGuid();

        await NewService().EnsureSitesAsync([
            WithCultures(Declaration(Declared), new SiteCultureDefinition("en-us", true), new SiteCultureDefinition("fr", false)),
            WithCultures(Declaration(other), new SiteCultureDefinition("en-us", true), new SiteCultureDefinition("es", false))]);

        Assert.Multiple(async () =>
        {
            Assert.That((await StoredCulturesAsync(Declared)).Select(c => c.Culture), Is.EqualTo(new[] { "en-us", "fr" }));
            Assert.That((await StoredCulturesAsync(other)).Select(c => c.Culture), Is.EqualTo(new[] { "en-us", "es" }));
        });
    }

    [Test]
    public async Task EnsureSites_HostnameKinds_AreStoredAndSynced()
    {
        var site = Declaration(Declared, "Main", "www.example.com", "Admin.example.com");
        await NewService().EnsureSitesAsync([site with { HostnameKinds = new Dictionary<string, SiteHostnameKind> { ["Admin.example.com"] = SiteHostnameKind.Admin } }]);
        var first = (await StoredAsync(Declared)).Hostnames.ToDictionary(h => h.Hostname, h => h.Kind);

        await NewService().EnsureSitesAsync([site with { HostnameKinds = new Dictionary<string, SiteHostnameKind> { ["www.example.com"] = SiteHostnameKind.Public } }]);
        var second = (await StoredAsync(Declared)).Hostnames.ToDictionary(h => h.Hostname, h => h.Kind);

        Assert.Multiple(() =>
        {
            Assert.That(first["www.example.com"], Is.EqualTo(SiteHostnameKind.Both));
            Assert.That(first["admin.example.com"], Is.EqualTo(SiteHostnameKind.Admin));
            Assert.That(second["www.example.com"], Is.EqualTo(SiteHostnameKind.Public));
            Assert.That(second["admin.example.com"], Is.EqualTo(SiteHostnameKind.Both));
        });
    }

    [Test]
    public async Task EnsureSites_ExistingDefaultWithTheDeclaredId_SyncsNameAndHostnames()
    {
        await AddSiteAsync(Declared, "Old", isDefault: true, "old.example.com");

        var id = await NewService().EnsureSitesAsync([Declaration(Declared, "New", "b.example.com", "a.example.com", "c.example.com")]);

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
    public async Task EnsureSites_ExistingDefaultAlreadyInSync_ChangesNothing()
    {
        await AddSiteAsync(Declared, "Same", isDefault: true, "a.example.com");
        var before = await StoredAsync(Declared);

        await NewService().EnsureSitesAsync([Declaration(Declared, "Same", "A.example.com", "a.example.com")]);

        var after = await StoredAsync(Declared);
        Assert.Multiple(() =>
        {
            Assert.That(after.Name, Is.EqualTo("Same"));
            Assert.That(after.Hostnames.Single().Id, Is.EqualTo(before.Hostnames.Single().Id));
        });
    }

    [Test]
    public async Task EnsureSites_DeclarationWithoutAName_KeepsTheExistingName()
    {
        await AddSiteAsync(Declared, "Kept", isDefault: true);

        await NewService().EnsureSitesAsync([Declaration(Declared, null)]);

        Assert.That((await StoredAsync(Declared)).Name, Is.EqualTo("Kept"));
    }

    [Test]
    public async Task EnsureSites_ExistingDefaultWithAnotherId_IsKeptUnchanged()
    {
        var existing = Guid.NewGuid();
        await AddSiteAsync(existing, "Existing", isDefault: true);

        var id = await NewService().EnsureSitesAsync([Declaration(Declared, "Seeded", "x.example.com")]);

        await using var ctx = TestContexts.Cms(_db);
        Assert.Multiple(async () =>
        {
            Assert.That(id, Is.EqualTo(existing));
            Assert.That((await StoredAsync(existing)).Name, Is.EqualTo("Existing"));
            Assert.That(await ctx.Set<SiteDTO>().CountAsync(), Is.EqualTo(1));
        });
        _registry.Received(1).Invalidate();
    }

    [Test]
    public async Task EnsureSites_ExistingDefaultAndNothingDeclared_IsReturned()
    {
        var existing = Guid.NewGuid();
        await AddSiteAsync(existing, "Existing", isDefault: true);

        Assert.That(await NewService().EnsureSitesAsync([]), Is.EqualTo(existing));
    }

    [Test]
    public async Task EnsureSites_DeclaredSiteExistsButIsNotDefault_BecomesTheDefault()
    {
        await AddSiteAsync(Declared, "Demoted", isDefault: false);

        var id = await NewService().EnsureSitesAsync([Declaration(Declared, "Demoted")]);

        Assert.Multiple(async () =>
        {
            Assert.That(id, Is.EqualTo(Declared));
            Assert.That((await StoredAsync(Declared)).IsDefault, Is.True);
        });
    }

    [Test]
    public async Task EnsureSites_InvalidAndTakenHostnames_AreSkipped()
    {
        await AddSiteAsync(Guid.NewGuid(), "Other", isDefault: false, "taken.example.com");

        await NewService().EnsureSitesAsync([Declaration(Declared, "Mine", "https://bad", "taken.example.com", "mine.example.com")]);

        Assert.That((await StoredAsync(Declared)).Hostnames.Select(h => (h.Hostname, h.IsPrimary)),
            Is.EqualTo(new[] { ("mine.example.com", true) }));
    }

    [Test]
    public async Task EnsureSites_AnotherHostCreatesItFirst_ReturnsTheWinner()
    {
        var winner = Guid.NewGuid();
        await using var ctx = TestContexts.Cms(_db, new RacingSaveInterceptor(() => AddSiteAsync(winner, "Winner", isDefault: true)));

        var id = await NewService(ctx).EnsureSitesAsync([]);

        Assert.That(id, Is.EqualTo(winner));
        _registry.Received(1).Invalidate();
    }

    [Test]
    public async Task EnsureSites_SaveFailsWithNoWinner_Throws()
    {
        await using var ctx = TestContexts.Cms(_db, new RacingSaveInterceptor());

        Assert.That(async () => await NewService(ctx).EnsureSitesAsync([]),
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
    public async Task EnsureSites_DeclaredCultures_AreNormalizedAndTheDefaultIsMarked()
    {
        await NewService().EnsureSitesAsync([WithCultures(Declaration(Declared),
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
    public async Task EnsureSites_CultureWithoutADefault_MakesTheFirstTheDefault()
    {
        await NewService().EnsureSitesAsync([WithCultures(Declaration(Declared),
            new SiteCultureDefinition("de", false),
            new SiteCultureDefinition("fr", false))]);

        Assert.That((await StoredCulturesAsync(Declared)).Single(c => c.IsDefault).Culture, Is.EqualTo("de"));
    }

    [Test]
    public async Task EnsureSites_InvalidCultures_AreSkipped()
    {
        await NewService().EnsureSitesAsync([WithCultures(Declaration(Declared),
            new SiteCultureDefinition("not a tag", false),
            new SiteCultureDefinition("en-us", true))]);

        Assert.That((await StoredCulturesAsync(Declared)).Select(c => c.Culture), Is.EqualTo(new[] { "en-us" }));
    }

    [Test]
    public async Task EnsureSites_NewCultureCollidingWithARouteFirstSegment_IsSkipped()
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

        await NewService().EnsureSitesAsync([WithCultures(Declaration(Declared),
            new SiteCultureDefinition("en-us", true),
            new SiteCultureDefinition("fr", false))]);

        Assert.That((await StoredCulturesAsync(Declared)).Select(c => c.Culture), Is.EqualTo(new[] { "en-us" }));
    }

    [Test]
    public async Task EnsureSites_ChangingTheDefaultCulture_IsRefusedAndTheExistingDefaultIsKept()
    {
        await NewService().EnsureSitesAsync([WithCultures(Declaration(Declared),
            new SiteCultureDefinition("en-us", true),
            new SiteCultureDefinition("fr", false))]);

        await NewService().EnsureSitesAsync([WithCultures(Declaration(Declared),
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
    public async Task EnsureSites_ChangingTheDefaultCultureToANewCulture_KeepsTheDefaultAndEnablesItAsAPrefix()
    {
        await NewService().EnsureSitesAsync([WithCultures(Declaration(Declared),
            new SiteCultureDefinition("en-us", true))]);

        await NewService().EnsureSitesAsync([WithCultures(Declaration(Declared),
            new SiteCultureDefinition("de", true))]);

        var cultures = await StoredCulturesAsync(Declared);
        Assert.Multiple(() =>
        {
            Assert.That(cultures.Single(c => c.IsDefault).Culture, Is.EqualTo("en-us"));
            Assert.That(cultures.Single(c => c.Culture == "de").IsDefault, Is.False);
        });
    }

    [Test]
    public async Task EnsureSites_CulturesNotDeclared_KeepsTheExistingOnes()
    {
        await NewService().EnsureSitesAsync([WithCultures(Declaration(Declared, "Seeded"),
            new SiteCultureDefinition("en-us", true),
            new SiteCultureDefinition("fr", false))]);

        await NewService().EnsureSitesAsync([Declaration(Declared, "Renamed")]);

        Assert.That((await StoredCulturesAsync(Declared)).Select(c => c.Culture), Is.EqualTo(new[] { "en-us", "fr" }));
    }

    [Test]
    public async Task EnsureSites_DeclaredPublicFlags_AreStored()
    {
        await NewService().EnsureSitesAsync([WithCultures(Declaration(Declared),
            new SiteCultureDefinition("en-us", true),
            new SiteCultureDefinition("fr", false, IsPublic: false))]);

        Assert.That((await StoredCulturesAsync(Declared)).Select(c => (c.Culture, c.IsPublic)), Is.EqualTo(new[]
        {
            ("en-us", true),
            ("fr", false)
        }));
    }

    [Test]
    public async Task EnsureSites_DefaultCultureDeclaredAdminOnly_IsStillPublic()
    {
        await NewService().EnsureSitesAsync([WithCultures(Declaration(Declared),
            new SiteCultureDefinition("en-us", true, IsPublic: false))]);

        Assert.That((await StoredCulturesAsync(Declared)).Single(c => c.IsDefault).IsPublic, Is.True);
    }

    [Test]
    public async Task EnsureSites_CultureNoLongerDeclared_KeepsItsPublicFlag()
    {
        await NewService().EnsureSitesAsync([WithCultures(Declaration(Declared),
            new SiteCultureDefinition("en-us", true),
            new SiteCultureDefinition("fr", false, IsPublic: false))]);

        await NewService().EnsureSitesAsync([Declaration(Declared)]);

        Assert.That((await StoredCulturesAsync(Declared)).Single(c => c.Culture == "fr").IsPublic, Is.False);
    }

    [Test]
    public async Task EnsureSites_ReDeclaredWithoutTheFlag_IsPublicAgain()
    {
        await NewService().EnsureSitesAsync([WithCultures(Declaration(Declared),
            new SiteCultureDefinition("en-us", true),
            new SiteCultureDefinition("fr", false, IsPublic: false))]);

        await NewService().EnsureSitesAsync([WithCultures(Declaration(Declared),
            new SiteCultureDefinition("en-us", true),
            new SiteCultureDefinition("fr", false))]);

        Assert.That((await StoredCulturesAsync(Declared)).Single(c => c.Culture == "fr").IsPublic, Is.True);
    }

    [Test]
    public async Task SetThemes_ValidatesAndSavesBothSides()
    {
        await AddSiteAsync(Declared, "Site", isDefault: true);
        var catalog = Catalog(Theme("Acme", "public", "admin"), Theme("Pub", "public"), Theme("Adm", "admin"));
        var mirror = Substitute.For<ITenantMirror>();

        var service = new SiteService(TestContexts.Cms(_db), _registry, mirror: mirror, themes: catalog);
        var set = await service.SetThemesAsync(Declared, "acme", "ACME");
        var site = await StoredAsync(Declared);

        Assert.Multiple(async () =>
        {
            Assert.That(set, Is.EqualTo((true, (string?)null)));
            Assert.That(site.PublicTheme, Is.EqualTo("Acme"));
            Assert.That(site.AdminTheme, Is.EqualTo("Acme"));
            _registry.Received(1).Invalidate();
            await mirror.Received(1).TryMirrorAsync(Guid.Empty, Arg.Any<CancellationToken>());
        });

        var unchanged = await service.SetThemesAsync(Declared, "Acme", "Acme");
        Assert.That(unchanged, Is.EqualTo((true, (string?)null)));

        var cleared = await service.SetThemesAsync(Declared, "", "  ");
        Assert.Multiple(async () =>
        {
            Assert.That(cleared, Is.EqualTo((true, (string?)null)));
            Assert.That((await StoredAsync(Declared)).PublicTheme, Is.Null);
            Assert.That((await StoredAsync(Declared)).AdminTheme, Is.Null);
        });
    }

    [Test]
    public async Task SetThemes_InvalidChoicesOrMissingSite_AreRefused()
    {
        await AddSiteAsync(Declared, "Site", isDefault: true);
        var catalog = Catalog(Theme("Pub", "public"), Theme("Adm", "admin"));
        var service = NewService(themes: catalog);

        Assert.Multiple(async () =>
        {
            Assert.That(await service.SetThemesAsync(Declared, "Missing", null), Is.EqualTo((false, "Theme 'Missing' is not installed.")));
            Assert.That(await service.SetThemesAsync(Declared, "Adm", null), Is.EqualTo((false, "Theme 'Adm' does not support the public theme.")));
            Assert.That(await service.SetThemesAsync(Declared, null, "Pub"), Is.EqualTo((false, "Theme 'Pub' does not support the admin theme.")));
            Assert.That(await service.SetThemesAsync(Guid.NewGuid(), null, null), Is.EqualTo((false, "Site not found.")));
            Assert.That(await NewService().SetThemesAsync(Declared, "Pub", null), Is.EqualTo((false, "Theme 'Pub' is not installed.")));
        });
    }

    [Test]
    public async Task EnsureSites_SeedFillsOnlyEmptyThemes_AndNeverReplaces()
    {
        var catalog = Catalog(Theme("Acme", "public", "admin"), Theme("Other", "public", "admin"));
        var seeded = Declaration(Declared, "Main") with { PublicTheme = "Acme", AdminTheme = "Acme" };

        await NewService(themes: catalog).EnsureSitesAsync([seeded]);
        Assert.Multiple(async () =>
        {
            Assert.That((await StoredAsync(Declared)).PublicTheme, Is.EqualTo("Acme"));
            Assert.That((await StoredAsync(Declared)).AdminTheme, Is.EqualTo("Acme"));
        });

        await NewService(themes: catalog).SetThemesAsync(Declared, "Other", "Other");
        await NewService(themes: catalog).EnsureSitesAsync([seeded]);
        Assert.Multiple(async () =>
        {
            Assert.That((await StoredAsync(Declared)).PublicTheme, Is.EqualTo("Other"));
            Assert.That((await StoredAsync(Declared)).AdminTheme, Is.EqualTo("Other"));
        });

        await NewService(themes: catalog).SetThemesAsync(Declared, null, null);
        await NewService(themes: catalog).EnsureSitesAsync([seeded]);
        Assert.Multiple(async () =>
        {
            Assert.That((await StoredAsync(Declared)).PublicTheme, Is.EqualTo("Acme"));
            Assert.That((await StoredAsync(Declared)).AdminTheme, Is.EqualTo("Acme"));
        });
    }

    [Test]
    public async Task EnsureSites_InvalidOrIncompleteSeedThemes_AreIgnored()
    {
        var catalog = Catalog(Theme("Pub", "public"));
        await NewService(themes: catalog).EnsureSitesAsync([Declaration(Declared, "Main") with { PublicTheme = "Missing", AdminTheme = "Pub" }]);
        Assert.Multiple(async () =>
        {
            Assert.That((await StoredAsync(Declared)).PublicTheme, Is.Null);
            Assert.That((await StoredAsync(Declared)).AdminTheme, Is.Null);
        });

        await NewService(themes: catalog).EnsureSitesAsync([Declaration(Declared, "Main") with { PublicTheme = "Pub", AdminTheme = "Missing" }]);
        Assert.That((await StoredAsync(Declared)).PublicTheme, Is.EqualTo("Pub"));
    }

    [Test]
    public async Task SiteInfo_IncludesThemes()
    {
        await AddSiteAsync(Declared, "Main", isDefault: true);
        await NewService(themes: Catalog(Theme("Acme", "public", "admin"))).SetThemesAsync(Declared, "Acme", "Acme");

        var info = await NewService().GetAsync(Declared);

        Assert.That((info!.PublicTheme, info.AdminTheme), Is.EqualTo(("Acme", "Acme")));
    }

    [Test]
    public async Task SetThemes_AThemeUninstalledSince_DoesNotBlockTheOtherSide_ButCannotBeChosenAgain()
    {
        await AddSiteAsync(Declared, "Site", isDefault: true);
        await NewService(themes: Catalog(Theme("Old", "public", "admin"))).SetThemesAsync(Declared, "Old", "Old");
        var service = NewService(themes: Catalog(Theme("New", "public", "admin")));

        var kept = await service.SetThemesAsync(Declared, "old ", "New");
        var stored = await StoredAsync(Declared);
        await service.SetThemesAsync(Declared, null, "New");
        var again = await service.SetThemesAsync(Declared, "Old", "New");

        Assert.Multiple(() =>
        {
            Assert.That(kept, Is.EqualTo((true, (string?)null)));
            Assert.That((stored.PublicTheme, stored.AdminTheme), Is.EqualTo(("Old", "New")));
            Assert.That(again, Is.EqualTo((false, "Theme 'Old' is not installed.")));
        });
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task SetDefault_CopiesTheChangeToEveryTenantItTouches(bool sameTenant)
    {
        var second = Guid.NewGuid();
        await AddSiteAsync(Declared, "Former", isDefault: true);
        await AddSiteAsync(second, "Next", isDefault: false);
        var formerTenant = Guid.NewGuid();
        var nextTenant = sameTenant ? formerTenant : Guid.NewGuid();
        await using (var ctx = TestContexts.Cms(_db))
        {
            (await ctx.Set<SiteDTO>().SingleAsync(s => s.Id == Declared)).TenantId = formerTenant;
            (await ctx.Set<SiteDTO>().SingleAsync(s => s.Id == second)).TenantId = nextTenant;
            await ctx.SaveChangesAsync();
        }
        var mirrored = new List<Guid>();
        var mirror = Substitute.For<ITenantMirror>();
        mirror.TryMirrorAsync(Arg.Do<Guid>(mirrored.Add), Arg.Any<CancellationToken>()).Returns(Task.CompletedTask);

        await new SiteService(TestContexts.Cms(_db), _registry, mirror: mirror).SetDefaultAsync(second);

        Assert.That(mirrored, Is.EqualTo(sameTenant ? new[] { formerTenant } : new[] { formerTenant, nextTenant }));
    }
}
