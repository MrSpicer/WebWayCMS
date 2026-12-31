using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Attributes;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.Permissions;
using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Data.Services.Variants;
using WebWayCMS.Linking;
using WebWayCMS.Models.CMSRoute;
using WebWayCMS.ViewComponents;

namespace WebWayCMS.Presentation.Tests;

[TestFixture]
public class RouteNavigationViewComponentTests
{
    private ICMSRouteRegistry _routeRegistry = null!;
    private RouteNavigationViewComponent _component = null!;
    private WidgetComponentHarness.Context _widget = null!;

    [SetUp]
    public void SetUp()
    {
        _routeRegistry = RegistrySubstitutes.Routes();
        _component = new RouteNavigationViewComponent(_routeRegistry);
        _widget = WidgetComponentHarness.Attach(_component);
        _widget.Hit("RouteNavigation", WidgetRenderMode.View, "default", "view.Default");
        _widget.Hit("RouteNavigation", WidgetRenderMode.View, "Menu", "view.Menu");
        _widget.Hit("RouteNavigation", WidgetRenderMode.Admin, "default", "admin.default");
    }

    private void Routes(params CMSRouteDTO[] routes)
        => _routeRegistry.GetActiveRoutesAsync(Arg.Any<CancellationToken>()).Returns(routes.ToList());

    // Named by default — an unnamed route is filtered out, so tests that care about
    // filtering/nesting need a name. Use Unnamed(...) to exercise the skip behaviour.
    private static CMSRouteDTO Route(string pattern, bool reserved = false, string? navigationName = null) => new()
    {
        Pattern = pattern,
        NavigationName = navigationName ?? pattern,
        IsReserved = reserved
    };

    private static CMSRouteDTO Unnamed(string pattern, string? navigationName = null) => new()
    {
        Pattern = pattern,
        NavigationName = navigationName
    };

    private RouteNavigationViewModel Invoke(RouteNavigationConfiguration? config = null)
        => (RouteNavigationViewModel)ViewComponentHarness.Model(_component.InvokeAsync(config).GetAwaiter().GetResult())!;

    [Test]
    public void Constructor_Null_Throws()
        => Assert.That(() => new RouteNavigationViewComponent(null!), Throws.ArgumentNullException);

    [Test]
    public void Invoke_NullConfig_ExcludesParameterizedPatterns_AndSortsByName()
    {
        Routes(
            Route("/home"),
            Route("/blog/{slug}"),
            Route("/about"),
            Route("/articles/{id:int}"));

        var result = _component.InvokeAsync().GetAwaiter().GetResult();
        var vm = (RouteNavigationViewModel)ViewComponentHarness.Model(result)!;

        Assert.Multiple(() =>
        {
            Assert.That(ViewComponentHarness.ViewName(result), Is.EqualTo("view.Default"));
            Assert.That(vm.Items.Select(i => i.Path), Is.EqualTo(new[] { "/about", "/home" }));
            Assert.That(vm.Items.Select(i => i.Title), Is.EqualTo(new[] { "/about", "/home" }));
        });
    }

    [Test]
    public void Invoke_EmptyActiveRoutes_RendersEmptyList()
    {
        Routes();

        Assert.That(Invoke().Items, Is.Empty);
    }

    [Test]
    public void Invoke_ExcludesReservedRoutes_ByDefault()
    {
        Routes(Route("/home"), Route("/blocked", reserved: true));

        Assert.That(Invoke().Items.Select(i => i.Path), Is.EqualTo(new[] { "/home" }));
    }

    [Test]
    public void Invoke_IncludeReserved_KeepsReservedRoutes()
    {
        Routes(Route("/home"), Route("/blocked", reserved: true));

        var vm = Invoke(new RouteNavigationConfiguration { IncludeReserved = true });

        Assert.That(vm.Items.Select(i => i.Path), Is.EqualTo(new[] { "/blocked", "/home" }));
    }

    [Test]
    public void Invoke_ExcludesAdminRoutes_ByDefault()
    {
        Routes(Route("/wadmin/page"), Route("/public"));

        Assert.That(Invoke().Items.Select(i => i.Path), Is.EqualTo(new[] { "/public" }));
    }

    [Test]
    public void Invoke_PublicRouteSharingTheAdminPrefix_StaysInThePublicNav()
    {
        // The admin partition must land on a segment boundary: '/wadmin-guide' is a public page.
        Routes(Route("/wadmin-guide"), Route("/wadministration"), Route("/wadmin"));

        Assert.That(Invoke().Items.Select(i => i.Path),
            Is.EqualTo(new[] { "/wadmin-guide", "/wadministration" }));
    }

    [Test]
    public void Invoke_AdminRoutes_ExcludesPublicRoutesSharingTheAdminPrefix()
    {
        Routes(Route("/wadmin-guide"), Route("/wadmin"), Route("/wadmin/pages"));

        var vm = Invoke(new RouteNavigationConfiguration { AdminRoutes = true });

        Assert.That(vm.Items.Select(i => i.Path), Is.EqualTo(new[] { "/wadmin" }));
    }

    [Test]
    public void Invoke_AdminRoutes_IncludesOnlyAdminRoutes_AndCustomView()
    {
        Routes(Route("/wadmin/page"), Route("/public"));

        var result = _component.InvokeAsync(new RouteNavigationConfiguration { AdminRoutes = true, ViewName = "Menu" }).GetAwaiter().GetResult();
        var vm = (RouteNavigationViewModel)ViewComponentHarness.Model(result)!;

        Assert.Multiple(() =>
        {
            Assert.That(ViewComponentHarness.ViewName(result), Is.EqualTo("view.Menu"));
            Assert.That(vm.Items.Select(i => i.Path), Is.EqualTo(new[] { "/wadmin/page" }));
        });
    }

    [Test]
    public void Invoke_BlankViewName_FallsBackToDefaultView()
    {
        Routes(Route("/home"));

        var result = _component.InvokeAsync(new RouteNavigationConfiguration { ViewName = "   " }).GetAwaiter().GetResult();

        Assert.That(ViewComponentHarness.ViewName(result), Is.EqualTo("view.Default"));
    }

    [Test]
    public void Invoke_NestsDescendantsUnderTheirAncestorPattern()
    {
        Routes(Route("/blog"), Route("/blog/news"), Route("/blog/news/2026"));

        var vm = Invoke();

        Assert.Multiple(() =>
        {
            Assert.That(vm.Items.Select(i => i.Path), Is.EqualTo(new[] { "/blog" }));
            Assert.That(vm.Items[0].Children.Single().Path, Is.EqualTo("/blog/news"));
            Assert.That(vm.Items[0].Children[0].Children.Single().Path, Is.EqualTo("/blog/news/2026"));
        });
    }

    [Test]
    public void Invoke_MissingIntermediateRoute_NestsUnderNearestSurvivingAncestor()
    {
        Routes(Route("/blog"), Route("/blog/news/2026"));

        var vm = Invoke();

        Assert.Multiple(() =>
        {
            Assert.That(vm.Items.Select(i => i.Path), Is.EqualTo(new[] { "/blog" }));
            Assert.That(vm.Items[0].Children.Single().Path, Is.EqualTo("/blog/news/2026"));
        });
    }

    [Test]
    public void Invoke_OrphanWithNoAncestorRoute_StaysAtRoot()
    {
        Routes(Route("/blog/news"));

        Assert.That(Invoke().Items.Select(i => i.Path), Is.EqualTo(new[] { "/blog/news" }));
    }

    [Test]
    public void Invoke_SiteRoot_IsASiblingAndAdoptsNothing()
    {
        Routes(Route("/"), Route("/about"));

        var vm = Invoke();

        Assert.Multiple(() =>
        {
            Assert.That(vm.Items.Select(i => i.Path), Is.EqualTo(new[] { "/", "/about" }));
            Assert.That(vm.Items[0].Children, Is.Empty);
        });
    }

    [Test]
    public void Invoke_DuplicatePatterns_AreCollapsedToOneItem()
    {
        Routes(Route("/home"), Route("/home"));

        Assert.That(Invoke().Items.Select(i => i.Path), Is.EqualTo(new[] { "/home" }));
    }

    [Test]
    public void Invoke_SortsEveryLevelByNameCaseInsensitively_ThenByPath()
    {
        Routes(
            Route("/wadmin", navigationName: "Dashboard"),
            Route("/wadmin/users", navigationName: "Users"),
            Route("/wadmin/roles", navigationName: "roles"),
            Route("/zeta", navigationName: "Same"),
            Route("/alpha", navigationName: "same"),
            Route("/apples", navigationName: "Apples"));

        var vm = Invoke(new RouteNavigationConfiguration { AdminRoutes = false });
        var admin = Invoke(new RouteNavigationConfiguration { AdminRoutes = true });

        Assert.Multiple(() =>
        {
            Assert.That(vm.Items.Select(i => i.Path), Is.EqualTo(new[] { "/apples", "/alpha", "/zeta" }));
            Assert.That(admin.Items.Single().Children.Select(i => i.Title), Is.EqualTo(new[] { "roles", "Users" }));
        });
    }

    [Test]
    public void Invoke_UsesNavigationNameAsLinkText()
    {
        Routes(Route("/about-us", navigationName: "About Us"));

        var vm = Invoke();

        Assert.Multiple(() =>
        {
            Assert.That(vm.Items.Single().Title, Is.EqualTo("About Us"));
            Assert.That(vm.Items.Single().Path, Is.EqualTo("/about-us"));
        });
    }

    [Test]
    public void Invoke_RoutesWithNoNavigationName_AreOmitted()
    {
        Routes(Route("/home"), Unnamed("/hidden"));

        Assert.That(Invoke().Items.Select(i => i.Path), Is.EqualTo(new[] { "/home" }));
    }

    [Test]
    public void Invoke_WhitespaceNavigationName_IsTreatedAsUnnamed()
    {
        Routes(Route("/home"), Unnamed("/blank", "   "));

        Assert.That(Invoke().Items.Select(i => i.Path), Is.EqualTo(new[] { "/home" }));
    }

    [Test]
    public void Invoke_NamedChildOfUnnamedParent_RisesToTheRoot()
    {
        Routes(Unnamed("/blog"), Route("/blog/news", navigationName: "News"));

        var vm = Invoke();

        Assert.Multiple(() =>
        {
            Assert.That(vm.Items.Select(i => i.Path), Is.EqualTo(new[] { "/blog/news" }));
            Assert.That(vm.Items.Single().Title, Is.EqualTo("News"));
        });
    }

    private static ICmsLinkBuilder Links(string culture, params string[] order)
    {
        var links = Substitute.For<ICmsLinkBuilder>();
        links.Culture.Returns(culture);
        links.CultureOrder.Returns(order);
        links.Url(Arg.Any<string>()).Returns(ci => "/" + culture + ci.Arg<string>());
        return links;
    }

    private RouteNavigationViewComponent LinkedComponent(ICmsLinkBuilder links)
    {
        var component = new RouteNavigationViewComponent(_routeRegistry, links);
        var widget = WidgetComponentHarness.Attach(component);
        widget.Hit("RouteNavigation", WidgetRenderMode.View, "default", "view.Default");
        return component;
    }

    [Test]
    public void Invoke_WithALinkBuilder_KeepsTheBestCultureRowPerRouteItemAndPrefixesIt()
    {
        var routeItem = Guid.NewGuid();
        Routes(
            Route("/about", navigationName: "About") with { RouteNodeId = routeItem },
            Route("/a-propos", navigationName: "À propos") with { RouteNodeId = routeItem, Culture = "fr" });
        var component = LinkedComponent(Links("fr", "fr", string.Empty));

        var vm = (RouteNavigationViewModel)ViewComponentHarness.Model(component.InvokeAsync().GetAwaiter().GetResult())!;

        Assert.Multiple(() =>
        {
            Assert.That(vm.Items, Has.Count.EqualTo(1));
            Assert.That(vm.Items[0].Path, Is.EqualTo("/fr/a-propos"));
            Assert.That(vm.Items[0].Title, Is.EqualTo("À propos"));
        });
    }

    [TestCase("/fr")]
    [TestCase("/fr/")]
    public void Invoke_WithACulturePrefix_SiteRootAdoptsNothing(string root)
    {
        Routes(new[] { "/", "/about", "/about/team" }.Select(p => Route(p) with { RouteNodeId = Guid.NewGuid() }).ToArray());
        var links = Links("fr", "fr", string.Empty);
        links.Url("/").Returns(root);

        var vm = (RouteNavigationViewModel)ViewComponentHarness.Model(LinkedComponent(links).InvokeAsync().GetAwaiter().GetResult())!;

        Assert.Multiple(() =>
        {
            Assert.That(vm.Items.Select(i => i.Path), Is.EqualTo(new[] { root, "/fr/about" }));
            Assert.That(vm.Items[0].Children, Is.Empty);
            Assert.That(vm.Items[1].Children.Select(i => i.Path), Is.EqualTo(new[] { "/fr/about/team" }));
        });
    }

    [Test]
    public void Invoke_WithALinkBuilder_RowCultureOutsideTheChain_IsDropped()
    {
        var routeItem = Guid.NewGuid();
        Routes(Route("/accueil") with { RouteNodeId = routeItem, Culture = "zz" });
        var component = LinkedComponent(Links("fr", "fr", string.Empty));

        var vm = (RouteNavigationViewModel)ViewComponentHarness.Model(component.InvokeAsync().GetAwaiter().GetResult())!;

        Assert.That(vm.Items, Is.Empty);
    }

    /// <summary>The admin menu's titles on a screen whose content chain is the default variant alone.</summary>
    private IEnumerable<string> AdminMenuTitles(string? selection, bool withSites = true)
    {
        var routeItem = Guid.NewGuid();
        Routes(
            Route("/wadmin", navigationName: "Dashboard") with { RouteNodeId = routeItem },
            Route("/wadmin", navigationName: "Tableau de bord") with { RouteNodeId = routeItem, Culture = "fr" });

        var sites = Substitute.For<ISiteContext>();
        sites.Cultures.Returns([new SiteCultureInfo("en", true, 0), new SiteCultureInfo("fr", false, 1), new SiteCultureInfo("fr-ca", false, 2)]);
        var component = new RouteNavigationViewComponent(_routeRegistry, Links(string.Empty, string.Empty), withSites ? sites : null);
        var widget = WidgetComponentHarness.Attach(component);
        widget.Hit("RouteNavigation", WidgetRenderMode.View, "default", "view.Default");
        component.HttpContext.Items[AdminCultureSelection.SelectionItemKey] = selection;

        var result = component.InvokeAsync(new RouteNavigationConfiguration { AdminRoutes = true }).GetAwaiter().GetResult();
        return ((RouteNavigationViewModel)ViewComponentHarness.Model(result)!).Items.Select(i => i.Title);
    }

    [TestCase("fr", "Tableau de bord")]
    [TestCase("fr-ca", "Tableau de bord")]
    [TestCase("en", "Dashboard")]
    [TestCase("de", "Dashboard")]
    [TestCase(null, "Dashboard")]
    public void Invoke_AdminRoutes_FollowTheSelectedAdminCultureNotTheContentCulture(string? selection, string expected)
        => Assert.That(AdminMenuTitles(selection), Is.EqualTo(new[] { expected }));

    [Test]
    public void Invoke_AdminRoutes_WithoutASiteContext_UseTheContentCulture()
        => Assert.That(AdminMenuTitles("fr", withSites: false), Is.EqualTo(new[] { "Dashboard" }));

    /// <summary>A component whose user may not view <paramref name="refused"/>.</summary>
    private void WithPermissions(params Guid[] refused)
    {
        var pages = Substitute.For<IContentStore<PageDTO>>();
        var all = new List<PageDTO> { new(), new() };
        pages.GetAllAsync(Arg.Any<CancellationToken>()).Returns(all);
        var filters = Substitute.For<IContentPermissionFilters>();
        var asked = false;
        filters.VisibleAsync("pages", Arg.Is<IReadOnlyList<PageDTO>>(l => l == all), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                asked = true;
                return new List<PageDTO>();
            });
        filters.WasRefused(Arg.Any<Guid>()).Returns(c => asked && refused.Contains(c.Arg<Guid>()));
        _component = new RouteNavigationViewComponent(_routeRegistry, pages: pages, readFilters: filters);
        _widget = WidgetComponentHarness.Attach(_component);
        _widget.Hit("RouteNavigation", WidgetRenderMode.View, "default", "view.Default");
    }

    private static CMSRouteDTO PageRoute(string pattern, Guid page) => Route(pattern) with { OwningContentNodeId = page, OwningContentType = "Page" };

    [Test]
    public void Invoke_LeavesOutPagesTheUserMayNotView_AndTheirWidgetsRoutes()
    {
        var (open, secret) = (Guid.NewGuid(), Guid.NewGuid());
        WithPermissions(secret);
        Routes(
            PageRoute("/open", open),
            PageRoute("/secret", secret),
            Route("/secret/list") with { OwningContentNodeId = Guid.NewGuid(), DataTokensJson = $$"""{"ParentPageNodeId":"{{secret}}"}""" },
            Route("/code") with { DataTokensJson = """{"ParentPageNodeId":"no id"}""" },
            Route("/manual") with { DataTokensJson = "not json" });

        Assert.That(Invoke().Items.Select(i => i.Path), Is.EqualTo(new[] { "/code", "/manual", "/open" }));
    }

    [Test]
    public void Invoke_TheAdminMenu_IsNotFiltered()
    {
        var page = Guid.NewGuid();
        WithPermissions(page);
        Routes(PageRoute("/wadmin/users", page));

        Assert.That(Invoke(new RouteNavigationConfiguration { AdminRoutes = true }).Items, Has.Count.EqualTo(1));
    }

    [TestCase(false)]
    [TestCase(true)]
    public void Invoke_LeavesOutAHiddenPage_ItsWidgets_AndEveryPageBelowIt(bool withFilters)
    {
        var (open, hidden, child, grandchild) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var pages = Substitute.For<IContentStore<PageDTO>>();
        pages.GetAllAsync(Arg.Any<CancellationToken>()).Returns(
            [Page(grandchild, child), Page(child, hidden), Page(hidden, null, isHidden: true), Page(open, null)]);
        var filters = Substitute.For<IContentPermissionFilters>();
        _component = new RouteNavigationViewComponent(_routeRegistry, pages: pages, readFilters: withFilters ? filters : null);
        _widget = WidgetComponentHarness.Attach(_component);
        _widget.Hit("RouteNavigation", WidgetRenderMode.View, "default", "view.Default");
        _widget.Hit("RouteNavigation", WidgetRenderMode.Admin, "default", "admin.default");
        Routes(
            PageRoute("/open", open),
            PageRoute("/hidden", hidden),
            PageRoute("/hidden/child", child),
            PageRoute("/elsewhere", grandchild),
            Route("/hidden/list") with { OwningContentNodeId = Guid.NewGuid(), DataTokensJson = $$"""{"ParentPageNodeId":"{{hidden}}"}""" },
            PageRoute("/wadmin/x", hidden));

        Assert.That(Invoke().Items.Select(i => i.Path), Is.EqualTo(new[] { "/open" }));
        Assert.That(Invoke(new RouteNavigationConfiguration { AdminRoutes = true }).Items, Has.Count.EqualTo(1), "the admin menu shows it");
    }

    private static PageDTO Page(Guid id, Guid? parent, bool isHidden = false)
    {
        var page = new PageDTO { Version = new ContentVersion { NodeId = id, Node = new ContentNode { Id = id, IsHidden = isHidden } } };
        if (parent is { } parentId)
            page.Version.SetRelation("ParentNodeId", parentId, RelationKind.Containment);
        return page;
    }
}
