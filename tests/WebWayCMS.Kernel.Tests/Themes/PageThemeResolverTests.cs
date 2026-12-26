using Microsoft.Extensions.Options;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Data.Services.Themes;
using WebWayCMS.Data.Services.Variants;
using WebWayCMS.Models.Page;
using WebWayCMS.Services.Themes;
using WebWayCMS.Startup;

namespace WebWayCMS.Kernel.Tests.Themes;

[TestFixture]
public class PageThemeResolverTests
{
    private static readonly Guid Site = Guid.NewGuid();
    private static readonly Guid Page = Guid.NewGuid();
    private readonly ISiteContext _siteContext = Substitute.For<ISiteContext>();
    private readonly ISiteRegistry _registry = Substitute.For<ISiteRegistry>();
    private readonly ICMSRouteService _routes = Substitute.For<ICMSRouteService>();

    [SetUp]
    public void SetUp()
    {
        _siteContext.SiteId.Returns(Site);
        _registry.ThemesOf(Arg.Any<Guid?>()).Returns(new SiteThemes("Pub", "Adm"));
        _routes.GetByOwningContentAsync(Page, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<List<CMSRouteDTO>?>(null));
    }

    private PageThemeResolver Resolver(IThemeCatalog? catalog = null, string? ignore = null, bool noSite = false, SiteThemes? themes = null)
    {
        _siteContext.SiteId.Returns(noSite ? (Guid?)null : Site);
        if (themes != null)
            _registry.ThemesOf(Arg.Any<Guid?>()).Returns(themes);
        return new PageThemeResolver(_siteContext, _registry,
            catalog ?? new ThemeCatalog([Theme("Pub", "public", "admin"), Theme("Adm", "public", "admin")]),
            _routes, Options.Create(new ThemesOptions { Ignore = ignore }));
    }

    private static InstalledTheme Theme(string name, params string[] supports)
        => new(new ThemeManifest { Name = name, Supports = supports.ToList() }, name);

    [Test]
    public void Constructor_NullArguments_Throw()
    {
        var catalog = new ThemeCatalog([]);
        var options = Options.Create(new ThemesOptions());
        Assert.Multiple(() =>
        {
            Assert.That(() => new PageThemeResolver(null!, _registry, catalog, _routes, options), Throws.ArgumentNullException);
            Assert.That(() => new PageThemeResolver(_siteContext, null!, catalog, _routes, options), Throws.ArgumentNullException);
            Assert.That(() => new PageThemeResolver(_siteContext, _registry, null!, _routes, options), Throws.ArgumentNullException);
            Assert.That(() => new PageThemeResolver(_siteContext, _registry, catalog, null!, options), Throws.ArgumentNullException);
            Assert.That(() => new PageThemeResolver(_siteContext, _registry, catalog, _routes, null!), Throws.ArgumentNullException);
        });
    }

    [Test]
    public async Task ResolvePageThemeAsync_ChoosesPublicAdminOrLayoutPublic()
    {
        _routes.GetByOwningContentAsync(Page, Arg.Any<CancellationToken>()).Returns((List<CMSRouteDTO>?)null);
        var resolver = Resolver();

        Assert.That(await resolver.ResolvePageThemeAsync(Page), Is.EqualTo("Pub"));

        _routes.GetByOwningContentAsync(Page, Arg.Any<CancellationToken>())
            .Returns([new CMSRouteDTO { Pattern = "/about" }]);
        Assert.That(await resolver.ResolvePageThemeAsync(Page), Is.EqualTo("Pub"));

        _routes.GetByOwningContentAsync(Page, Arg.Any<CancellationToken>())
            .Returns([new CMSRouteDTO { Pattern = "/wadmin/pages" }]);
        Assert.That(await resolver.ResolvePageThemeAsync(Page), Is.EqualTo("Adm"));
        Assert.That(await resolver.ResolvePageThemeAsync(Page, isLayout: true), Is.EqualTo("Pub"));
    }

    [Test]
    public async Task ResolvePageThemeAsync_NoSiteNoThemesOrIgnored_ReturnsNull()
    {
        Assert.That(await Resolver(noSite: true).ResolvePageThemeAsync(Page), Is.Null);
        Assert.That(await Resolver().ResolvePageThemeAsync(Page), Is.EqualTo("Pub"));

        _siteContext.SiteId.Returns(Site);
        _registry.ThemesOf(Site).Returns((SiteThemes?)null);
        var none = new PageThemeResolver(_siteContext, _registry, new ThemeCatalog([]), _routes, Options.Create(new ThemesOptions()));
        Assert.That(await none.ResolvePageThemeAsync(Page), Is.Null);
        _registry.ThemesOf(Arg.Any<Guid?>()).Returns(new SiteThemes("Pub", "Adm"));

        _routes.GetByOwningContentAsync(Page, Arg.Any<CancellationToken>()).Returns([new CMSRouteDTO { Pattern = "/wadmin/x" }]);
        Assert.That(await Resolver(ignore: "Admin").ResolvePageThemeAsync(Page), Is.Null);
        Assert.That(await Resolver(ignore: "All").ResolvePageThemeAsync(Page), Is.Null);
    }

    [Test]
    public async Task ResolvePageThemeAsync_ResolvesInstalledSupportedThemeWhitespaceMissingAndUnsupported()
    {
        Assert.Multiple(async () =>
        {
            Assert.That(await Resolver(catalog: new ThemeCatalog([Theme("Adm", "admin")]), themes: new SiteThemes("  ", "Missing"))
                .ResolvePageThemeAsync(Page), Is.Null);

            Assert.That(await Resolver(catalog: new ThemeCatalog([Theme("Adm", "admin"), Theme("Pub", "public")]), themes: new SiteThemes("Adm", "Pub"))
                .ResolvePageThemeAsync(Page), Is.Null, "an admin-only public theme is not used");

            Assert.That(await Resolver(catalog: new ThemeCatalog([Theme("Pub", "public"), Theme("Adm", "admin")]), themes: new SiteThemes("pub", "adm"))
                .ResolvePageThemeAsync(Page), Is.EqualTo("Pub"), "canonical casing from the catalogue");
        });
    }

    private readonly Dictionary<Guid, PageDTO> _drafts = [];

    /// <summary>A resolver that also reads drafts: no page has a published route unless a test gives it one.</summary>
    private PageThemeResolver DraftResolver(IContentStore<RouteDTO>? routeItems = null)
    {
        _routes.GetByOwningContentAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns([]);
        var pages = Substitute.For<IContentStore<PageDTO>>();
        pages.GetCurrentDraftAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(c => _drafts.GetValueOrDefault(c.Arg<Guid>()));
        return new PageThemeResolver(_siteContext, _registry, new ThemeCatalog([Theme("Pub", "public"), Theme("Adm", "admin")]),
            _routes, Options.Create(new ThemesOptions()), pages, routeItems, new ContentVariantScope());
    }

    private void Draft(Guid id, string slug, Guid? parent = null, params Guid[] routeItems)
    {
        var version = new ContentVersion { NodeId = id, Slug = slug };
        if (parent is { } target)
            version.SetRelations(PageModel.ParentRelation, [target], RelationKind.Containment);
        version.SetRelations(PageModel.RouteRelation, routeItems, RelationKind.Owned);
        _drafts[id] = new PageDTO { Version = version };
    }

    [TestCase("wadmin", "Adm")]
    [TestCase("/wadmin/tools", "Adm")]
    [TestCase("about", "Pub")]
    public async Task ResolvePageThemeAsync_ANeverPublishedTopPage_GoesByItsSlug(string slug, string expected)
    {
        var resolver = DraftResolver();
        Draft(Page, slug);

        Assert.That(await resolver.ResolvePageThemeAsync(Page), Is.EqualTo(expected));
    }

    [Test]
    public async Task ResolvePageThemeAsync_ANeverPublishedPageBelowAnother_GoesByItsNearestPublishedOrTopParent()
    {
        var (parent, top) = (Guid.NewGuid(), Guid.NewGuid());
        var resolver = DraftResolver();
        Draft(Page, "report", parent);
        Draft(parent, "tools", top);
        Draft(top, "wadmin");

        var byTopSlug = await resolver.ResolvePageThemeAsync(Page);
        _routes.GetByOwningContentAsync(parent, Arg.Any<CancellationToken>()).Returns([new CMSRouteDTO { Pattern = "/public/tools" }]);
        var byParentsRoute = await resolver.ResolvePageThemeAsync(Page);

        Assert.That((byTopSlug, byParentsRoute), Is.EqualTo(("Adm", "Pub")));
    }

    [Test]
    public async Task ResolvePageThemeAsync_ANeverPublishedPage_GoesByItsExplicitRouteItem()
    {
        var (derived, gone, explicitPublic, explicitAdmin) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var routeItems = Substitute.For<IContentStore<RouteDTO>>();
        routeItems.GetCurrentDraftAsync(gone, Arg.Any<CancellationToken>()).Returns((RouteDTO?)null);
        routeItems.GetCurrentDraftAsync(derived, Arg.Any<CancellationToken>()).Returns(new RouteDTO { Mode = RouteMode.Derived, Pattern = "/wadmin/old" });
        routeItems.GetCurrentDraftAsync(explicitPublic, Arg.Any<CancellationToken>()).Returns(new RouteDTO { Mode = RouteMode.Explicit, Pattern = "/shop" });
        routeItems.GetCurrentDraftAsync(explicitAdmin, Arg.Any<CancellationToken>()).Returns(new RouteDTO { Mode = RouteMode.Explicit, Pattern = "wadmin/shop" });

        var resolver = DraftResolver(routeItems);
        Draft(Page, "shop", null, derived, gone, explicitPublic);
        var none = await resolver.ResolvePageThemeAsync(Page);
        Draft(Page, "shop", null, explicitPublic, explicitAdmin);
        var one = await resolver.ResolvePageThemeAsync(Page);

        Assert.That((none, one), Is.EqualTo(("Pub", "Adm")));
    }

    [Test]
    public async Task ResolvePageThemeAsync_AnUnknownPage_OrAParentCycle_IsPublic()
    {
        var resolver = DraftResolver();
        var unknown = await resolver.ResolvePageThemeAsync(Page);
        Draft(Page, "wadmin", Page);
        var cycle = await resolver.ResolvePageThemeAsync(Page);

        Assert.That((unknown, cycle), Is.EqualTo(("Pub", "Pub")));
    }

    [Test]
    public async Task ResolvePageThemeAsync_AThemeNotInstalled_WarnsOncePerSiteAndName()
    {
        var site = Guid.NewGuid();
        var events = new List<Serilog.Events.LogEvent>();
        var sink = Substitute.For<Serilog.Core.ILogEventSink>();
        sink.When(s => s.Emit(Arg.Any<Serilog.Events.LogEvent>())).Do(c => { lock (events) events.Add(c.Arg<Serilog.Events.LogEvent>()); });
        var previous = Serilog.Log.Logger;
        Serilog.Log.Logger = new Serilog.LoggerConfiguration().WriteTo.Sink(sink).CreateLogger();
        try
        {
            var resolver = Resolver(catalog: new ThemeCatalog([]));
            _siteContext.SiteId.Returns(site);
            await resolver.ResolvePageThemeAsync(Page);
            await resolver.ResolvePageThemeAsync(Page);
        }
        finally
        {
            Serilog.Log.Logger = previous;
        }

        Assert.That(events.Count(e => e.Level == Serilog.Events.LogEventLevel.Warning
            && e.Properties.TryGetValue("SiteId", out var id) && id.ToString() == site.ToString()), Is.EqualTo(1));
    }
}
