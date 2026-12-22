using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Data.Services.Variants;

namespace WebWayCMS.Data.Tests;

[TestFixture]
public class CMSRouteServiceTests
{
    private string _db = null!;
    private ICMSRouteRegistry _registry = null!;

    [SetUp]
    public void SetUp()
    {
        _db = TestContexts.NewDb();
        _registry = RegistrySubstitutes.Routes();
    }

    private CmsDbContext NewContext() => TestContexts.Cms(_db);

    private CMSRouteService NewService() => new(NewContext(), _registry);

    private async Task SeedAsync(params CMSRouteDTO[] routes)
    {
        await using var ctx = NewContext();
        ctx.Set<CMSRouteDTO>().AddRange(routes);
        await ctx.SaveChangesAsync();

        var active = await ctx.Set<CMSRouteDTO>()
            .OrderBy(r => r.Order)
            .ThenBy(r => r.Pattern.Length)
            .ToListAsync();
        _registry.GetActiveRoutesAsync(Arg.Any<CancellationToken>()).Returns(active);
    }

    private static CMSRouteDTO RouteRow(string pattern, bool isReserved = false,
        Guid? id = null, Guid? owningContentNodeId = null, int order = 0, Guid? routeNodeId = null) => new()
    {
        Id = id ?? Guid.NewGuid(),
        Pattern = pattern,
        IsReserved = isReserved,
        OwningContentType = "Page",
        OwningContentNodeId = owningContentNodeId,
        RouteNodeId = routeNodeId,
        Order = order
    };

    private sealed class ThrowingCmsDbContext : CmsDbContext
    {
        public ThrowingCmsDbContext(DbContextOptions<CmsDbContext> options) : base(options) { }

        public override Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
            => throw new DbUpdateException("conflict", (Exception?)null);
    }

    private CMSRouteService NewThrowingService(string db)
    {
        var options = new DbContextOptionsBuilder<CmsDbContext>()
            .UseInMemoryDatabase(db)
            .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;
        return new CMSRouteService(new ThrowingCmsDbContext(options), _registry);
    }

    private sealed class FixedReadContext(params ContentVariant[] entries) : IContentReadContext
    {
        private readonly ContentVariantChain _chain = new(entries);

        public ContentReadMode Mode => ContentReadMode.Published;
        public string Culture => _chain.Entries[0].Culture;
        public string Segment => _chain.Entries[0].Segment;
        public ContentVariantChain Variants => _chain;
    }

    [Test]
    public async Task MatchRouteAsync_ReadChain_PrefersTheRequestedCulturesRow()
    {
        var requested = RouteRow("/accueil") with { Culture = "fr" };
        var fallback = RouteRow("/about");
        await SeedAsync(fallback, requested);
        var service = new CMSRouteService(NewContext(), _registry,
            readContext: new FixedReadContext(new ContentVariant("fr", string.Empty)));

        var match = await service.MatchRouteAsync("/accueil");

        Assert.That(match?.Route.Id, Is.EqualTo(requested.Id));
    }

    [Test]
    public async Task MatchRouteAsync_ReadChain_LiteralRouteBeatsAParameterizedRowInTheRequestedCulture()
    {
        var requestedCatchAll = RouteRow("/about/{slug}") with { Culture = "fr" };
        var defaultLiteral = RouteRow("/about/team");
        await SeedAsync(defaultLiteral, requestedCatchAll);
        var service = new CMSRouteService(NewContext(), _registry,
            readContext: new FixedReadContext(new ContentVariant("fr", string.Empty), new ContentVariant(string.Empty, string.Empty)));

        var match = await service.MatchRouteAsync("/about/team");

        Assert.That(match?.Route.Id, Is.EqualTo(defaultLiteral.Id));
    }

    [Test]
    public async Task MatchRouteAsync_ReadChain_IgnoresRoutesOutsideTheChain()
    {
        var german = RouteRow("/ueber-uns") with { Culture = "de" };
        await SeedAsync(german);
        var service = new CMSRouteService(NewContext(), _registry,
            readContext: new FixedReadContext(new ContentVariant("fr", string.Empty), new ContentVariant(string.Empty, string.Empty)));

        var match = await service.MatchRouteAsync("/ueber-uns");

        Assert.That(match, Is.Null);
    }

    [Test]
    public async Task MatchRouteAsync_ParameterizedRoute_MatchesWhenNoLiteralDoes()
    {
        var article = RouteRow("/about/{slug}");
        await SeedAsync(article);

        var match = await NewService().MatchRouteAsync("/about/team");

        Assert.That(match?.Route.Id, Is.EqualTo(article.Id));
    }

    [Test]
    public async Task MatchRouteAsync_ReadChain_FallsBackToTheDefaultCulturesRow()
    {
        var requested = RouteRow("/accueil") with { Culture = "fr" };
        var fallback = RouteRow("/about");
        await SeedAsync(fallback, requested);
        var service = new CMSRouteService(NewContext(), _registry,
            readContext: new FixedReadContext(new ContentVariant("fr", string.Empty)));

        var match = await service.MatchRouteAsync("/about");

        Assert.That(match?.Route.Id, Is.EqualTo(fallback.Id));
    }

    [Test]
    public void ReadCultures_NoReadContext_IsTheDefaultCulture()
    {
        var method = typeof(CMSRouteService).GetMethod("ReadCultures",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
        var cultures = (IReadOnlyList<string>)method.Invoke(NewService(), null)!;

        Assert.That(cultures, Is.EqualTo(new[] { string.Empty }));
    }

    [Test]
    public void ReadCultures_Chain_DeduplicatesTheCultures()
    {
        var service = new CMSRouteService(NewContext(), _registry,
            readContext: new FixedReadContext(new ContentVariant("fr", "seg"), new ContentVariant("fr", string.Empty)));
        var method = typeof(CMSRouteService).GetMethod("ReadCultures",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;

        var cultures = (IReadOnlyList<string>)method.Invoke(service, null)!;

        Assert.That(cultures, Is.EqualTo(new[] { "fr", string.Empty }));
    }

    [Test]
    public async Task IsPatternAvailableAsync_WritesInTheVariantScopesCulture()
    {
        await SeedAsync(RouteRow("/x") with { Culture = "fr" });
        var scope = new ContentVariantScope();
        using var _ = scope.Use(new ContentVariant("fr", string.Empty));
        var service = new CMSRouteService(NewContext(), _registry, variantScope: scope);

        Assert.That(await service.IsPatternAvailableAsync("/x"), Is.False);
    }

    [Test]
    public async Task IsPatternAvailableAsync_NonDefaultRow_RefusesAShadowedDefaultFallback()
    {
        await SeedAsync(RouteRow("/about") with { Culture = string.Empty, OwningContentNodeId = Guid.NewGuid() });
        var scope = new ContentVariantScope();
        using var _ = scope.Use(new ContentVariant("fr-ca", string.Empty));
        var service = new CMSRouteService(NewContext(), _registry, variantScope: scope);

        var shadowed = await service.IsPatternAvailableAsync("/about");
        var free = await service.IsPatternAvailableAsync("/other");
        Assert.Multiple(() =>
        {
            Assert.That(shadowed, Is.False, "a translation's literal row would shadow the default page's fallback URL in fr-ca");
            Assert.That(free, Is.True);
        });
    }

    [Test]
    public async Task IsPatternAvailableAsync_DefaultRow_RefusesWhenANonDefaultRowAlreadyHasThePattern()
    {
        await SeedAsync(RouteRow("/about") with { Culture = "fr-ca", OwningContentNodeId = Guid.NewGuid() });
        var service = new CMSRouteService(NewContext(), _registry);

        Assert.That(await service.IsPatternAvailableAsync("/about"), Is.False);
    }

    [Test]
    public async Task IsPatternAvailableAsync_ParentCultureFallback_Overlaps()
    {
        var sites = Substitute.For<ISiteRegistry>();
        sites.CulturesOf(Arg.Any<Guid?>()).Returns(new List<SiteCultureInfo>
        {
            new("en-us", true, 0), new("fr", false, 1), new("fr-ca", false, 2),
        });
        await SeedAsync(RouteRow("/about") with { Culture = "fr", OwningContentNodeId = Guid.NewGuid() });
        var scope = new ContentVariantScope();
        using var _ = scope.Use(new ContentVariant("fr-ca", string.Empty));
        var service = new CMSRouteService(NewContext(), _registry, variantScope: scope, siteRegistry: sites);

        Assert.That(await service.IsPatternAvailableAsync("/about"), Is.False);
    }

    [Test]
    public async Task IsPatternAvailableAsync_UnrelatedCultures_DoNotOverlap()
    {
        var sites = Substitute.For<ISiteRegistry>();
        sites.CulturesOf(Arg.Any<Guid?>()).Returns(new List<SiteCultureInfo>
        {
            new("en-us", true, 0), new("fr", false, 1), new("de", false, 2),
        });
        await SeedAsync(RouteRow("/about") with { Culture = "de", OwningContentNodeId = Guid.NewGuid() });
        var scope = new ContentVariantScope();
        using var _ = scope.Use(new ContentVariant("fr", string.Empty));
        var service = new CMSRouteService(NewContext(), _registry, variantScope: scope, siteRegistry: sites);

        Assert.That(await service.IsPatternAvailableAsync("/about"), Is.True);
    }

    [Test]
    public async Task IsPatternAvailableAsync_SameOwnerOrRouteNodeAcrossCultures_IsAllowed()
    {
        var owner = Guid.NewGuid();
        var routeNode = Guid.NewGuid();
        await SeedAsync(RouteRow("/about") with { Culture = string.Empty, OwningContentNodeId = owner, RouteNodeId = routeNode });
        var scope = new ContentVariantScope();
        using var _ = scope.Use(new ContentVariant("fr-ca", string.Empty));
        var byOwner = new CMSRouteService(NewContext(), _registry, variantScope: scope);
        var byRouteNode = new CMSRouteService(NewContext(), _registry, variantScope: scope);

        var ownerAllowed = await byOwner.IsPatternAvailableAsync("/about", excludeNodeId: owner);
        var routeNodeAllowed = await byRouteNode.IsPatternAvailableAsync("/about", excludeRouteNodeId: routeNode);
        Assert.Multiple(() =>
        {
            Assert.That(ownerAllowed, Is.True);
            Assert.That(routeNodeAllowed, Is.True);
        });
    }

    [Test]
    public async Task UpsertAsync_NonDefaultRowShadowingADefaultFallback_IsRefused()
    {
        var defaultOwner = Guid.NewGuid();
        await NewService().UpsertAsync(RouteRow("/about", owningContentNodeId: defaultOwner));
        var scope = new ContentVariantScope();
        using var _ = scope.Use(new ContentVariant("fr-ca", string.Empty));
        var service = new CMSRouteService(NewContext(), _registry, variantScope: scope);

        var result = await service.UpsertAsync(RouteRow("/about", owningContentNodeId: Guid.NewGuid()) with { Culture = "fr-ca" });

        Assert.Multiple(() =>
        {
            Assert.That(result.Success, Is.False);
            Assert.That(result.ErrorMessage, Does.Contain("already in use"));
        });
    }

    [Test]
    public async Task UpsertAsync_SameOwnerAcrossCultures_AndSameManualRow_AreAllowed()
    {
        var owner = Guid.NewGuid();
        await NewService().UpsertAsync(RouteRow("/about", owningContentNodeId: owner));
        await NewService().UpsertAsync(RouteRow("/manual", owningContentNodeId: null));
        var scope = new ContentVariantScope();
        using var _ = scope.Use(new ContentVariant("fr-ca", string.Empty));
        var service = new CMSRouteService(NewContext(), _registry, variantScope: scope);

        var translated = await service.UpsertAsync(RouteRow("/about", owningContentNodeId: owner) with { Culture = "fr-ca" });
        // The same manual row (same culture and pattern, no owner) replaces itself; another pattern in fr-ca is free.
        var manual = await NewService().UpsertAsync(RouteRow("/manual", owningContentNodeId: null));
        var translatedManual = await service.UpsertAsync(RouteRow("/manuel", owningContentNodeId: null) with { Culture = "fr-ca" });

        Assert.Multiple(() =>
        {
            Assert.That(translated.Success, Is.True);
            Assert.That(manual.Success, Is.True);
            Assert.That(translatedManual.Success, Is.True);
        });
    }

    [Test]
    public async Task UpsertAsync_PatternStartingWithAnEnabledCulture_IsRefused()
    {
        var sites = Substitute.For<ISiteRegistry>();
        sites.CulturesOf(Arg.Any<Guid?>()).Returns(new List<SiteCultureInfo> { new("fr", false, 0) });
        var service = new CMSRouteService(NewContext(), _registry, siteRegistry: sites);

        var result = await service.UpsertAsync(RouteRow("/fr/about"));

        Assert.Multiple(() =>
        {
            Assert.That(result.Success, Is.False);
            Assert.That(result.ErrorMessage, Does.Contain("enabled culture"));
        });
    }

    [Test]
    public async Task UpsertAsync_RootPattern_WithSiteCultures_IsAllowed()
    {
        var sites = Substitute.For<ISiteRegistry>();
        sites.CulturesOf(Arg.Any<Guid?>()).Returns(new List<SiteCultureInfo> { new("fr", false, 0) });
        var service = new CMSRouteService(NewContext(), _registry, siteRegistry: sites);

        var result = await service.UpsertAsync(RouteRow("/"));

        Assert.That(result.Success, Is.True);
    }

    [Test]
    public async Task UpsertAsync_PatternNotAnEnabledCulture_WithSiteCultures_IsAllowed()
    {
        var sites = Substitute.For<ISiteRegistry>();
        sites.CulturesOf(Arg.Any<Guid?>()).Returns(new List<SiteCultureInfo> { new("fr", false, 0) });
        var service = new CMSRouteService(NewContext(), _registry, siteRegistry: sites);

        var result = await service.UpsertAsync(RouteRow("/about"));

        Assert.That(result.Success, Is.True);
    }

    [Test]
    public void Constructor_NullContext_Throws()
    {
        Assert.That(() => new CMSRouteService(null!, _registry), Throws.ArgumentNullException);
    }

    [Test]
    public void Constructor_NullRegistry_Throws()
    {
        Assert.That(() => new CMSRouteService(NewContext(), null!), Throws.ArgumentNullException);
    }

    [Test]
    public async Task MatchRouteAsync_ReservedRoute_ReturnsNull()
    {
        await SeedAsync(RouteRow("/test", isReserved: true));

        var result = await NewService().MatchRouteAsync("/test");

        Assert.That(result, Is.Null);
    }

    [Test]
    public async Task MatchRouteAsync_ReservedAndNonReserved_ReturnsNonReserved()
    {
        await SeedAsync(
            RouteRow("/test", isReserved: true, id: Guid.NewGuid()),
            RouteRow("/test-nonreserved", isReserved: false));

        var result = await NewService().MatchRouteAsync("/test-nonreserved");

        Assert.That(result, Is.Not.Null);
        Assert.That(result!.Route.Pattern, Is.EqualTo("/test-nonreserved"));
        Assert.That(result.Route.IsReserved, Is.False);
    }

    [Test]
    public async Task MatchRouteAsync_ReservedRouteIsSkipped_NonReservedRouteForOtherPatternStillMatches()
    {
        await SeedAsync(
            RouteRow("/reserved", isReserved: true),
            RouteRow("/available", isReserved: false));

        var result = await NewService().MatchRouteAsync("/available");

        Assert.That(result, Is.Not.Null);
        Assert.That(result!.Route.Pattern, Is.EqualTo("/available"));
        Assert.That(result.Route.IsReserved, Is.False);
    }

    [Test]
    public async Task MatchRouteAsync_NoMatch_ReturnsNull()
    {
        await SeedAsync(RouteRow("/test", isReserved: true));

        var result = await NewService().MatchRouteAsync("/nonexistent");

        Assert.That(result, Is.Null);
    }

    [Test]
    public async Task MatchRouteAsync_NonReservedRoute_NonMatchingPath_ReturnsNull()
    {
        await SeedAsync(RouteRow("/test", isReserved: false));

        var result = await NewService().MatchRouteAsync("/other");

        Assert.That(result, Is.Null);
    }

    [Test]
    public async Task IsPatternAvailableAsync_ReservedRoute_ReturnsFalse()
    {
        await SeedAsync(RouteRow("/test", isReserved: true));

        var available = await NewService().IsPatternAvailableAsync("/test");

        Assert.That(available, Is.False);
    }

    [Test]
    public async Task IsPatternAvailableAsync_NonReservedRoute_ReturnsFalse()
    {
        await SeedAsync(RouteRow("/test", isReserved: false));

        var available = await NewService().IsPatternAvailableAsync("/test");

        Assert.That(available, Is.False);
    }

    [Test]
    public async Task IsPatternAvailableAsync_NoConflictingRoute_ReturnsTrue()
    {
        await SeedAsync(RouteRow("/existing"));

        var available = await NewService().IsPatternAvailableAsync("/new");

        Assert.That(available, Is.True);
    }

    [Test]
    public async Task IsPatternAvailableAsync_ExcludeNodeId_AllowsSelf()
    {
        var owningNodeId = Guid.NewGuid();
        await SeedAsync(RouteRow("/test", owningContentNodeId: owningNodeId, isReserved: true));

        var available = await NewService().IsPatternAvailableAsync("/test", excludeNodeId: owningNodeId);

        Assert.That(available, Is.True);
    }

    [Test]
    public async Task IsPatternAvailableAsync_ExcludeRouteId_AllowsSelf()
    {
        var route = RouteRow("/test", isReserved: true);
        await SeedAsync(route);

        var available = await NewService().IsPatternAvailableAsync("/test", excludeRouteId: route.Id);

        Assert.That(available, Is.True);
    }

    [Test]
    public async Task GetActiveRoutesAsync_ReturnsReservedRoutes()
    {
        await SeedAsync(RouteRow("/test", isReserved: true));

        var routes = await NewService().GetActiveRoutesAsync();

        Assert.That(routes, Has.Count.EqualTo(1));
        Assert.That(routes[0].IsReserved, Is.True);
    }

    [Test]
    public async Task GetAllRoutesAsync_ReturnsAllRoutes()
    {
        await SeedAsync(RouteRow("/a"), RouteRow("/b"));

        var routes = await NewService().GetAllRoutesAsync();

        Assert.That(routes, Has.Count.EqualTo(2));
    }

    [Test]
    public void UpsertAsync_Null_Throws()
    {
        Assert.That(async () => await NewService().UpsertAsync(null!), Throws.ArgumentNullException);
    }

    [Test]
    public async Task UpsertAsync_AdminReservedPattern_IsRefused()
    {
        var reservations = Substitute.For<IAdminRouteReservations>();
        reservations.GetConflict(Arg.Any<string>()).Returns((string?)null);
        reservations.GetConflict("/wadmin/pages").Returns("taken by the admin");
        var service = new CMSRouteService(NewContext(), _registry, reservations);

        var refused = await service.UpsertAsync(new CMSRouteDTO { Pattern = "/WADMIN/pages/" });
        var free = await service.UpsertAsync(new CMSRouteDTO { Pattern = "/wadmin/users" });

        Assert.Multiple(() =>
        {
            Assert.That((refused.Success, refused.ErrorMessage), Is.EqualTo((false, "taken by the admin")));
            Assert.That(free.Success, Is.True);
        });
    }

    [Test]
    public void NoAdminRouteReservations_ReservesNothing()
    {
        Assert.That(new NoAdminRouteReservations().GetConflict("/wadmin/pages"), Is.Null);
    }

    [Test]
    public async Task UpsertAsync_StoresIsReserved()
    {
        var route = new CMSRouteDTO
        {
            Pattern = "/test",
            IsReserved = true
        };

        await NewService().UpsertAsync(route);

        _registry.Received().Invalidate();

        await using var verify = NewContext();
        var stored = await verify.Set<CMSRouteDTO>().FirstAsync(r => r.Pattern == "/test");
        Assert.That(stored.IsReserved, Is.True);
    }

    [Test]
    public async Task UpsertAsync_StoresNavigationName()
    {
        var route = new CMSRouteDTO { Pattern = "/test", NavigationName = "About Us" };

        await NewService().UpsertAsync(route);

        await using var verify = NewContext();
        var stored = await verify.Set<CMSRouteDTO>().FirstAsync(r => r.Pattern == "/test");
        Assert.That(stored.NavigationName, Is.EqualTo("About Us"));
    }

    [Test]
    public async Task UpsertAsync_ExistingRoute_ReplacesIt()
    {
        var owningNodeId = Guid.NewGuid();
        var existing = RouteRow("/test", owningContentNodeId: owningNodeId, id: Guid.NewGuid());
        await SeedAsync(existing);

        var replacement = new CMSRouteDTO
        {
            Pattern = "/test",
            OwningContentNodeId = owningNodeId,
            IsReserved = true
        };

        await NewService().UpsertAsync(replacement);

        _registry.Received().Invalidate();

        var routes = await NewService().GetByOwningContentAsync(owningNodeId);
        Assert.That(routes, Has.Count.EqualTo(1));
        Assert.That(routes[0].IsReserved, Is.True);
    }

    [Test]
    public async Task UpsertAsync_PresetId_IsKept()
    {
        var presetId = Guid.NewGuid();
        var route = new CMSRouteDTO { Id = presetId, Pattern = "/preset" };

        await NewService().UpsertAsync(route);

        await using var verify = NewContext();
        var stored = await verify.Set<CMSRouteDTO>().SingleAsync(r => r.Id == presetId);
        Assert.That(stored.Id, Is.EqualTo(presetId));
    }

    [Test]
    public async Task UpsertAsync_PatternRename_ReplacesOwnRow()
    {
        var owningNodeId = Guid.NewGuid();
        var existing = RouteRow("/old", owningContentNodeId: owningNodeId, id: Guid.NewGuid());
        await SeedAsync(existing);

        var renamed = new CMSRouteDTO
        {
            Id = existing.Id,
            Pattern = "/new",
            OwningContentNodeId = owningNodeId
        };

        var result = await NewService().UpsertAsync(renamed);

        Assert.Multiple(async () =>
        {
            Assert.That(result.Success, Is.True);
            Assert.That(result.Route!.Id, Is.EqualTo(existing.Id));
            var owned = await NewService().GetByOwningContentAsync(owningNodeId);
            Assert.That(owned, Has.Count.EqualTo(1));
            Assert.That(owned[0].Pattern, Is.EqualTo("/new"));
        });
    }

    [TestCase("/faq/topics/{topic}/page/{page:int}", "page")]
    [TestCase("/x/{Controller}", "controller")]
    [TestCase("/x/{action?}", "action")]
    [TestCase("/x/{area=main}", "area")]
    [TestCase("/x/{**handler}", "handler")]
    public async Task UpsertAsync_ReservedParameterName_ReturnsFailureWithoutWriting(string pattern, string reserved)
    {
        var result = await NewService().UpsertAsync(new CMSRouteDTO { Pattern = pattern, OwningContentNodeId = Guid.NewGuid() });

        Assert.Multiple(async () =>
        {
            Assert.That(result.Success, Is.False);
            Assert.That(result.Route, Is.Null);
            Assert.That(result.ErrorMessage, Does.Contain("'" + reserved + "'"));
            Assert.That(await NewService().GetAllRoutesAsync(), Is.Empty);
        });
        _registry.DidNotReceive().Invalidate();
    }

    [TestCase("/faq/topics/{topic}/page/{pageNumber:int}")]
    [TestCase("/x/{slug:regex(^[a-z]{2}$)}")]
    [TestCase("/x/{**slug}")]
    [TestCase("/x/pages/{id}")]
    [TestCase("/static/page")]
    public void FindReservedParameter_NonReservedNames_ReturnsNull(string pattern)
    {
        Assert.That(CMSRouteService.FindReservedParameter(pattern), Is.Null);
    }

    [Test]
    public async Task UpsertAsync_ForeignOwnerCollision_ReturnsFailure()
    {
        var pageA = Guid.NewGuid();
        var pageB = Guid.NewGuid();
        await SeedAsync(RouteRow("/docs/child", owningContentNodeId: pageA));

        var steal = new CMSRouteDTO { Pattern = "/docs/child", OwningContentNodeId = pageB };

        var result = await NewService().UpsertAsync(steal);

        Assert.Multiple(async () =>
        {
            Assert.That(result.Success, Is.False);
            Assert.That(result.ErrorMessage, Is.Not.Null);
            Assert.That(await NewService().GetByOwningContentAsync(pageA), Has.Count.EqualTo(1));
        });
    }

    [Test]
    public async Task UpsertAsync_RouteNodeOwnedByAnotherOwner_ReturnsFailureAndKeepsTheRow()
    {
        var pageA = Guid.NewGuid();
        var pageB = Guid.NewGuid();
        var routeNode = Guid.NewGuid();
        var row = RouteRow("/a", owningContentNodeId: pageA);
        row.RouteNodeId = routeNode;
        await SeedAsync(row);

        var steal = new CMSRouteDTO { Pattern = "/b", OwningContentNodeId = pageB, RouteNodeId = routeNode };

        var result = await NewService().UpsertAsync(steal);

        Assert.Multiple(async () =>
        {
            Assert.That(result.Success, Is.False);
            Assert.That(result.ErrorMessage, Is.EqualTo("This route belongs to another content item."));
            Assert.That((await NewService().GetByOwningContentAsync(pageA)).Single().Pattern, Is.EqualTo("/a"));
            Assert.That(await NewService().GetByOwningContentAsync(pageB), Is.Empty);
        });
    }

    [Test]
    public async Task UpsertAsync_RouteNodeOfTheSameOwner_ReplacesItsRow()
    {
        var page = Guid.NewGuid();
        var routeNode = Guid.NewGuid();
        var row = RouteRow("/a", owningContentNodeId: page);
        row.RouteNodeId = routeNode;
        await SeedAsync(row);

        var result = await NewService().UpsertAsync(new CMSRouteDTO { Pattern = "/b", OwningContentNodeId = page, RouteNodeId = routeNode });

        Assert.Multiple(async () =>
        {
            Assert.That(result.Success, Is.True);
            Assert.That((await NewService().GetByOwningContentAsync(page)).Single().Pattern, Is.EqualTo("/b"));
        });
    }

    [Test]
    public async Task UpsertAsync_ConcurrentInsertRaceLosesToUniqueIndex_ReturnsCollisionResult()
    {
        var service = NewThrowingService(_db);

        var result = await service.UpsertAsync(new CMSRouteDTO { Pattern = "/test" });

        Assert.Multiple(() =>
        {
            Assert.That(result.Success, Is.False);
            Assert.That(result.ErrorMessage, Is.EqualTo("This route pattern is already in use by another content item."));
            Assert.That(result.Route, Is.Null);
        });
        _registry.DidNotReceive().Invalidate();
    }

    [Test]
    public async Task UpsertAsync_SameOwnerDifferentPatterns_KeepsBoth()
    {
        var owner = Guid.NewGuid();

        await NewService().UpsertAsync(new CMSRouteDTO { Pattern = "/a", OwningContentNodeId = owner });
        await NewService().UpsertAsync(new CMSRouteDTO { Pattern = "/b", OwningContentNodeId = owner });

        var routes = await NewService().GetByOwningContentAsync(owner);
        Assert.That(routes, Has.Count.EqualTo(2));
    }

    [Test]
    public async Task IsPatternAvailableAsync_NullOwnerRow_IsNotIgnored()
    {
        await SeedAsync(RouteRow("/test", owningContentNodeId: null));

        var available = await NewService().IsPatternAvailableAsync("/test", excludeNodeId: Guid.NewGuid());

        Assert.That(available, Is.False);
    }

    [Test]
    public async Task GetByIdAsync_ReturnsIsReserved()
    {
        var route = RouteRow("/test", isReserved: true);
        await SeedAsync(route);

        var result = await NewService().GetByIdAsync(route.Id);

        Assert.That(result, Is.Not.Null);
        Assert.That(result!.IsReserved, Is.True);
    }

    [Test]
    public async Task GetByIdAsync_NotFound_ReturnsNull()
    {
        Assert.That(await NewService().GetByIdAsync(Guid.NewGuid()), Is.Null);
    }

    [Test]
    public async Task DeleteAsync_RemovesRoute()
    {
        var route = RouteRow("/test");
        await SeedAsync(route);

        var deleted = await NewService().DeleteAsync(route.Id);

        _registry.Received().Invalidate();

        Assert.That(deleted, Is.True);
        await using var verify = NewContext();
        Assert.That(await verify.Set<CMSRouteDTO>().AnyAsync(r => r.Id == route.Id), Is.False);
    }

    [Test]
    public async Task DeleteAsync_NotFound_ReturnsFalse()
    {
        Assert.That(await NewService().DeleteAsync(Guid.NewGuid()), Is.False);
    }

    [Test]
    public async Task DeleteByOwningContentAsync_FoundRoute_Deletes()
    {
        var owningNodeId = Guid.NewGuid();
        await SeedAsync(RouteRow("/test", owningContentNodeId: owningNodeId, isReserved: true));

        var deleted = await NewService().DeleteByOwningContentAsync(owningNodeId);

        _registry.Received().Invalidate();

        Assert.That(deleted, Is.True);
    }

    [Test]
    public async Task DeleteByOwningContentAsync_NoRoutes_ReturnsFalse()
    {
        Assert.That(await NewService().DeleteByOwningContentAsync(Guid.NewGuid()), Is.False);
    }

    [Test]
    public async Task DeleteByOwningContentsAsync_RemovesEveryListedOwnersRows()
    {
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        var other = Guid.NewGuid();
        await SeedAsync(
            RouteRow("/a", owningContentNodeId: first),
            RouteRow("/a/b", owningContentNodeId: first),
            RouteRow("/c", owningContentNodeId: second),
            RouteRow("/kept", owningContentNodeId: other),
            RouteRow("/manual"));

        var deleted = await NewService().DeleteByOwningContentsAsync([first, second]);

        var remaining = await NewService().GetAllRoutesAsync();
        Assert.Multiple(() =>
        {
            Assert.That(deleted, Is.EqualTo(3));
            Assert.That(remaining.Select(r => r.Pattern), Is.EquivalentTo(new[] { "/kept", "/manual" }));
        });
        _registry.Received().Invalidate();
    }

    [Test]
    public async Task DeleteByOwningContentsAsync_NothingToRemove_ReturnsZeroWithoutInvalidating()
    {
        await SeedAsync(RouteRow("/kept", owningContentNodeId: Guid.NewGuid()));
        _registry.ClearReceivedCalls();

        Assert.Multiple(async () =>
        {
            Assert.That(await NewService().DeleteByOwningContentsAsync([]), Is.Zero);
            Assert.That(await NewService().DeleteByOwningContentsAsync([Guid.NewGuid()]), Is.Zero);
        });
        _registry.DidNotReceive().Invalidate();
    }

    [Test]
    public async Task DeleteByNodesAsync_RemovesTheRowsTheNodesOwnOrProject()
    {
        var page = Guid.NewGuid();
        var routeItem = Guid.NewGuid();
        await SeedAsync(
            RouteRow("/page", owningContentNodeId: page),
            RouteRow("/projected", routeNodeId: routeItem),
            RouteRow("/kept", owningContentNodeId: Guid.NewGuid()),
            RouteRow("/manual"));

        var deleted = await NewService().DeleteByNodesAsync([page, routeItem]);

        var remaining = await NewService().GetAllRoutesAsync();
        Assert.Multiple(async () =>
        {
            Assert.That(deleted, Is.EqualTo(2));
            Assert.That(remaining.Select(r => r.Pattern), Is.EquivalentTo(new[] { "/kept", "/manual" }));
            Assert.That(await NewService().DeleteByNodesAsync([]), Is.Zero);
        });
    }

    [Test]
    public async Task GetByOwningContentAsync_ReturnsRoutes()
    {
        var owningNodeId = Guid.NewGuid();
        await SeedAsync(RouteRow("/test", owningContentNodeId: owningNodeId, isReserved: true));

        var routes = await NewService().GetByOwningContentAsync(owningNodeId);

        Assert.That(routes, Has.Count.EqualTo(1));
        Assert.That(routes[0].IsReserved, Is.True);
    }

    [TestCase("/", "/")]
    [TestCase("/test", "/test")]
    [TestCase("/TEST", "/test")]
    [TestCase("", "/")]
    [TestCase("  ", "/")]
    [TestCase("/test/", "/test")]
    [TestCase("test", "/test")]
    [TestCase("TEST", "/test")]
    public void NormalizePattern_NormalizesCorrectly(string input, string expected)
    {
        var result = CMSRouteService.NormalizePattern(input);
        Assert.That(result, Is.EqualTo(expected));
    }

    [Test]
    public void TryMatchPattern_ExactMatch_ReturnsEmptyDictionary()
    {
        var result = CMSRouteService.TryMatchPattern("/test", "/test");
        Assert.That(result, Is.Not.Null);
        Assert.That(result!, Is.Empty);
    }

    [Test]
    public void TryMatchPattern_NoBrace_NoMatch_ReturnsNull()
    {
        var result = CMSRouteService.TryMatchPattern("/test", "/other");
        Assert.That(result, Is.Null);
    }

    [Test]
    public void TryMatchPattern_SimpleParameter_ReturnsParamValue()
    {
        var result = CMSRouteService.TryMatchPattern("/{slug}", "/hello");
        Assert.That(result, Is.Not.Null);
        Assert.That(result!["slug"], Is.EqualTo("hello"));
    }

    [Test]
    public void TryMatchPattern_MultipleParameters_ReturnsAll()
    {
        var result = CMSRouteService.TryMatchPattern("/{category}/{slug}", "/news/article1");
        Assert.That(result, Is.Not.Null);
        Assert.That(result!["category"], Is.EqualTo("news"));
        Assert.That(result["slug"], Is.EqualTo("article1"));
    }

    [Test]
    public void TryMatchPattern_CatchAll_ReturnsRemaining()
    {
        var result = CMSRouteService.TryMatchPattern("/docs/{**slug}", "/docs/a/b/c");
        Assert.That(result, Is.Not.Null);
        Assert.That(result!["slug"], Is.EqualTo("a/b/c"));
    }

    [Test]
    public void TryMatchPattern_OptionalParameter_MatchesWhenPresent()
    {
        var result = CMSRouteService.TryMatchPattern("/page/{id?}", "/page/42");
        Assert.That(result, Is.Not.Null);
        Assert.That(result!["id"], Is.EqualTo("42"));
    }

    [Test]
    public void TryMatchPattern_OptionalParameter_MatchesWhenMissing()
    {
        var result = CMSRouteService.TryMatchPattern("/page/{id?}", "/page");
        Assert.That(result, Is.Not.Null);
        Assert.That(result!, Does.Not.ContainKey("id"));
    }

    [Test]
    public void TryMatchPattern_IntConstraint_MatchesDigits()
    {
        var result = CMSRouteService.TryMatchPattern("/product/{id:int}", "/product/99");
        Assert.That(result, Is.Not.Null);
        Assert.That(result!["id"], Is.EqualTo("99"));
    }

    [Test]
    public void TryMatchPattern_IntConstraint_RejectsNonDigits()
    {
        var result = CMSRouteService.TryMatchPattern("/product/{id:int}", "/product/abc");
        Assert.That(result, Is.Null);
    }

    [Test]
    public void TryMatchPattern_RegexConstraint_MatchesPattern()
    {
        var result = CMSRouteService.TryMatchPattern("/code/{token:regex(^[a-z]+$)}", "/code/hello");
        Assert.That(result, Is.Not.Null);
        Assert.That(result!["token"], Is.EqualTo("hello"));
    }

    [Test]
    public void TryMatchPattern_RegexConstraint_RejectsNonMatching()
    {
        var result = CMSRouteService.TryMatchPattern("/code/{token:regex(^[a-z]+$)}", "/code/123");
        Assert.That(result, Is.Null);
    }

    [Test]
    public void TryMatchPattern_GuidConstraint_MatchesGuid()
    {
        var id = Guid.NewGuid().ToString();
        var result = CMSRouteService.TryMatchPattern("/item/{id:guid}", $"/item/{id}");
        Assert.That(result, Is.Not.Null);
    }

    [Test]
    public void TryMatchPattern_GuidConstraint_RejectsNonGuid()
    {
        var result = CMSRouteService.TryMatchPattern("/item/{id:guid}", "/item/not-a-guid");
        Assert.That(result, Is.Null);
    }

    [Test]
    public void TryMatchPattern_LongConstraint_MatchesLong()
    {
        var result = CMSRouteService.TryMatchPattern("/entry/{logId:long}", "/entry/9876543210");
        Assert.That(result!["logId"], Is.EqualTo("9876543210"));
    }

    [Test]
    public void TryMatchPattern_LongConstraint_RejectsNonNumber()
    {
        var result = CMSRouteService.TryMatchPattern("/entry/{logId:long}", "/entry/abc");
        Assert.That(result, Is.Null);
    }

    [Test]
    public void TryMatchPattern_BoolConstraint_MatchesTrue()
    {
        var result = CMSRouteService.TryMatchPattern("/flag/{val:bool}", "/flag/true");
        Assert.That(result, Is.Not.Null);
    }

    [Test]
    public void TryMatchPattern_SegmentCountMismatch_ReturnsNull()
    {
        var result = CMSRouteService.TryMatchPattern("/a/{b}", "/a/b/c");
        Assert.That(result, Is.Null);
    }

    [Test]
    public void TryMatchPattern_OptionalWithConstraintMismatch_SkipsParam()
    {
        var result = CMSRouteService.TryMatchPattern("/item/{id:int?}", "/item");
        Assert.That(result, Is.Not.Null);
        Assert.That(result!, Does.Not.ContainKey("id"));
    }

    [Test]
    public void TryMatchPattern_LiteralAndParamPrefix_Match()
    {
        var result = CMSRouteService.TryMatchPattern("/p{page:int}", "/p42");
        Assert.That(result, Is.Not.Null);
        Assert.That(result!["page"], Is.EqualTo("42"));
    }

    [Test]
    public void TryMatchPattern_LiteralAndParamSuffix_Match()
    {
        var result = CMSRouteService.TryMatchPattern("/{slug}.html", "/article.html");
        Assert.That(result, Is.Not.Null);
        Assert.That(result!["slug"], Is.EqualTo("article"));
    }

    [Test]
    public void TryMatchPattern_ExtraPatternSegmentsWithOptionals_AllowsMissing()
    {
        var result = CMSRouteService.TryMatchPattern("/a/{b?}/{c?}", "/a");
        Assert.That(result, Is.Not.Null);
        Assert.That(result!, Is.Empty);
    }

    [Test]
    public void TryMatchPattern_InvalidRegex_ReturnsNull()
    {
        var result = CMSRouteService.TryMatchPattern("/code/{token:regex(***)}", "/code/abc");
        Assert.That(result, Is.Null);
    }

    [Test]
    public void TryMatchPattern_LiteralPrefixNoMatch_ReturnsNull()
    {
        var result = CMSRouteService.TryMatchPattern("/x{id:int}", "/y42");
        Assert.That(result, Is.Null);
    }

    [Test]
    public void TryMatchPattern_LiteralSuffixNoMatch_ReturnsNull()
    {
        var result = CMSRouteService.TryMatchPattern("/{slug}.htm", "/article.html");
        Assert.That(result, Is.Null);
    }

    [Test]
    public void TryMatchPattern_LiteralExactMatch_ReturnsEmpty()
    {
        var result = CMSRouteService.TryMatchPattern("/hello", "/hello");
        Assert.That(result, Is.Not.Null);
        Assert.That(result!, Is.Empty);
    }

    [Test]
    public void TryMatchPattern_LiteralParamPrefixRegex_Matches()
    {
        var result = CMSRouteService.TryMatchPattern("/p{page:regex(^\\d+$)}", "/p42");
        Assert.That(result, Is.Not.Null);
        Assert.That(result!["page"], Is.EqualTo("42"));
    }

    [Test]
    public void TryMatchPattern_LiteralParamPrefixRegex_RejectsNonMatch()
    {
        var result = CMSRouteService.TryMatchPattern("/p{page:regex(^\\d+$)}", "/pabc");
        Assert.That(result, Is.Null);
    }

    [Test]
    public void TryMatchPattern_UnbalancedBrace_ReturnsNull()
    {
        var result = CMSRouteService.TryMatchPattern("/bad{slug", "/badsomething");
        Assert.That(result, Is.Null);
    }

    [Test]
    public void TryMatchPattern_OptionalWithConstraintFails_Continues()
    {
        var result = CMSRouteService.TryMatchPattern("/item/{id:int?}", "/item/abc");
        Assert.That(result, Is.Not.Null);
        Assert.That(result!, Does.Not.ContainKey("id"));
    }

    [Test]
    public void TryMatchPattern_OptionalWithEmptyPathSeg_Continues()
    {
        var result = CMSRouteService.TryMatchPattern("/{id?}", "/");
        Assert.That(result, Is.Not.Null);
        Assert.That(result!, Does.Not.ContainKey("id"));
    }

    [Test]
    public void TryMatchPattern_CatchAll_NoExtraPathSegments_ReturnsEmpty()
    {
        var result = CMSRouteService.TryMatchPattern("/docs/{**slug}", "/docs");
        Assert.That(result, Is.Not.Null);
        Assert.That(result!, Is.Empty);
    }

    [Test]
    public void TryMatchPattern_ExtraRequiredSegmentAfterOptional_ReturnsNull()
    {
        var result = CMSRouteService.TryMatchPattern("/a/{b?}/{c}", "/a");
        Assert.That(result, Is.Null);
    }

    [Test]
    public void TryMatchPattern_UnknownConstraint_AcceptsValue()
    {
        var result = CMSRouteService.TryMatchPattern("/item/{id:unknown}", "/item/value");
        Assert.That(result, Is.Not.Null);
        Assert.That(result!["id"], Is.EqualTo("value"));
    }

    [Test]
    public void TryMatchPattern_LiteralPrefixParam_NoConstraint_Matches()
    {
        var result = CMSRouteService.TryMatchPattern("/p{page}", "/p42");
        Assert.That(result, Is.Not.Null);
        Assert.That(result!["page"], Is.EqualTo("42"));
    }

    [Test]
    public void TryMatchPattern_LiteralPrefixParam_ConstraintFails_ReturnsNull()
    {
        var result = CMSRouteService.TryMatchPattern("/p{id:int}", "/pabc");
        Assert.That(result, Is.Null);
    }

    [Test]
    public void TryMatchPattern_LiteralSuffixParam_WithConstraint_Matches()
    {
        var result = CMSRouteService.TryMatchPattern("/{id:int}.html", "/42.html");
        Assert.That(result, Is.Not.Null);
        Assert.That(result!["id"], Is.EqualTo("42"));
    }

    [Test]
    public void TryMatchPattern_LiteralSuffixParam_ConstraintFails_ReturnsNull()
    {
        var result = CMSRouteService.TryMatchPattern("/{id:int}.html", "/abc.html");
        Assert.That(result, Is.Null);
    }

    [Test]
    public void TryMatchPattern_ComplexLiteralParamMismatch_ReturnsNull()
    {
        var result = CMSRouteService.TryMatchPattern("/a{b}c", "/aXc");
        Assert.That(result, Is.Null);
    }

    [Test]
    public void TryMatchPattern_UnclosedBraceInLiteralParam_ReturnsNull()
    {
        var result = CMSRouteService.TryMatchPattern("/a{b}c{d", "/aXcY");
        Assert.That(result, Is.Null);
    }

    [Test]
    public void NormalizePattern_HandlesNull_ReturnsSlash()
    {
        var result = CMSRouteService.NormalizePattern(null!);
        Assert.That(result, Is.EqualTo("/"));
    }
}
