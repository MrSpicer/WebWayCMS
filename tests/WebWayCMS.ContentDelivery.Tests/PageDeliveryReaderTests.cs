using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Attributes;
using WebWayCMS.ContentZones;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.ContentTypes;
using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Data.Services.Variants;
using WebWayCMS.Forms;
using WebWayCMS.Models.ContentZone;
using WebWayCMS.Models.Page;
using WebWayCMS.Pages;
using WebWayCMS.Routing;
using WebWayCMS.Services.ContentWriting;
using WebWayCMS.Services.WidgetInheritance;

namespace WebWayCMS.ContentDelivery.Tests;

[TestFixture]
public class PageDeliveryReaderTests
{
    private sealed class OpenPage
    {
        public void Index() { }
    }

    private sealed class PageSettings
    {
        [FormProperty(Label = "Color")]
        public string Color { get; set; } = "red";

        [FormProperty(Label = "Internal")]
        [NotDelivered]
        public string Internal { get; set; } = "x";
    }

    private sealed class WidgetSettings : WidgetConfiguration
    {
        [FormProperty(Label = "Text")]
        public string Text { get; set; } = string.Empty;

        [FormProperty(Label = "Key")]
        [NotDelivered]
        public string Key { get; set; } = "secret";

        [ContentRelation("articles")]
        public Guid? ArticleId { get; set; }
    }

    private static readonly Guid PageId = Guid.NewGuid();
    private static readonly Guid LayoutId = Guid.NewGuid();

    private ICmsUrlMatcher _urls = null!;
    private IContentTypeRegistry _types = null!;
    private IContentWriteHandlerRegistry _handlers = null!;
    private IContentZoneReader _zones = null!;
    private IWidgetRegistry _widgets = null!;
    private IWidgetInheritanceResolver _inheritance = null!;
    private IPageLayoutResolver _layouts = null!;
    private IPageHeadBuilder _head = null!;
    private IPageControllerRegistry _pageTypes = null!;
    private ISiteContext _site = null!;
    private PageDTO _page = null!;
    private DefaultHttpContext _http = null!;
    private Dictionary<Guid, IReadOnlyList<PageZoneSlot>> _nested = null!;

    [SetUp]
    public void SetUp()
    {
        _page = new PageDTO
        {
            ControllerName = "Open", ViewName = "Wide",
            Version = new ContentVersion { NodeId = PageId, Node = new ContentNode { Id = PageId }, Title = "About", Slug = "about" },
        };
        _urls = Substitute.For<ICmsUrlMatcher>();
        _urls.Read(Arg.Any<string>()).Returns(c => new CmsUrlPath("", c.Arg<string>(), false));
        _urls.MatchAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns((CmsUrlMatch?)null);
        Match("/about");
        _types = Substitute.For<IContentTypeRegistry>();
        _types.Get("pages").Returns(new ContentTypeDescriptor("pages", typeof(PageDTO), null, null));
        var handler = Substitute.For<IContentWriteHandler>();
        handler.CreateEmptyUpsertViewModel().Returns(new PageUpsertViewModel());
        _handlers = Substitute.For<IContentWriteHandlerRegistry>();
        _handlers.GetHandler("pages").Returns(handler);
        _nested = [];
        _zones = Substitute.For<IContentZoneReader>();
        _zones.GetPageZoneSlotsAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns([]);
        _zones.GetViewModelByIdAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns((ContentZoneViewModel?)null);
        _zones.GetItemZoneSlotsAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>()).Returns(_nested);
        _widgets = Substitute.For<IWidgetRegistry>();
        _widgets.GetByNameAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(new WidgetRegistrationInfo());
        _widgets.GetByNameAsync("Gone", Arg.Any<CancellationToken>()).Returns((WidgetRegistrationInfo?)null);
        _inheritance = Substitute.For<IWidgetInheritanceResolver>();
        _layouts = Substitute.For<IPageLayoutResolver>();
        _layouts.ResolveForPageAsync(Arg.Any<PageDTO?>(), Arg.Any<object?>(), Arg.Any<CancellationToken>()).Returns((ResolvedPageLayout?)null);
        _head = Substitute.For<IPageHeadBuilder>();
        _head.BuildAsync(Arg.Any<HttpContext>(), Arg.Any<string?>(), Arg.Any<CancellationToken>())
            .Returns(c => new PageHead { Title = "Head", CanonicalUrl = c.Arg<HttpContext>().Request.Path });
        _pageTypes = Substitute.For<IPageControllerRegistry>();
        _pageTypes.GetByNameAsync("Open", Arg.Any<CancellationToken>()).Returns(new PageControllerInfo { Name = "Open", ControllerType = typeof(OpenPage) });
        _site = Substitute.For<ISiteContext>();
        _site.Cultures.Returns([new("en", true, 0), new("fr", false, 1)]);
        _http = new DefaultHttpContext();
    }

    private void Match(string path, Func<CmsUrlMatch, CmsUrlMatch>? change = null)
    {
        var match = new CmsUrlMatch(new CMSRouteDTO(), "Open", "Index", new Dictionary<string, object?> { ["slug"] = "one" })
        {
            Page = _page, Configuration = new PageSettings(),
            PageType = new PageControllerInfo { Name = "Open", ControllerType = typeof(OpenPage), ConfigurationType = typeof(PageSettings) },
        };
        _urls.MatchAsync(path, Arg.Any<CancellationToken>()).Returns(change == null ? match : change(match));
    }

    private PageDeliveryRules Rules()
    {
        var routes = Substitute.For<ICMSRouteRegistry>();
        routes.GetActiveRoutesAsync(Arg.Any<CancellationToken>()).Returns([]);
        return new PageDeliveryRules(_pageTypes, routes, Options.Create(new AdminPathOptions()));
    }

    private PageDeliveryReader Reader(params PermissionRuleDTO[] denied)
    {
        var access = TestContent.Access(denied);
        return new PageDeliveryReader(
            _urls, Rules(), Options.Create(new AdminPathOptions()), _types, new DeliveredFieldReader(_handlers, access), access,
            _zones, _widgets, _inheritance, _layouts, _head, _site);
    }

    /// <summary>Puts a zone with the widgets on the page, the layout or in a widget.</summary>
    private void Zone(Guid owner, string slot, params ContentZoneObject[] items)
    {
        var id = Guid.NewGuid();
        _zones.GetPageZoneSlotsAsync(owner, Arg.Any<CancellationToken>()).Returns([new PageZoneSlot(slot, id)]);
        _nested[owner] = [new PageZoneSlot(slot, id)];
        _zones.GetViewModelByIdAsync(id, Arg.Any<CancellationToken>()).Returns(new ContentZoneViewModel { Id = id, Name = slot, ZoneObjects = [.. items] });
    }

    private static ContentZoneObject Widget(string name, object? settings = null)
        => new() { Id = Guid.NewGuid(), ComponentName = name, ComponentProperties = settings ?? new WidgetSettings { Text = name } };

    [Test]
    public async Task GetByUrlAsync_IsThePage_WithSettingsRouteValuesAndHead()
    {
        var page = await Reader().GetByUrlAsync(_http, "/about");

        Assert.Multiple(() =>
        {
            Assert.That((page!.Id, page.Type, page.Title, page.Slug, page.Culture), Is.EqualTo((PageId, "pages", "About", "about", "en")));
            Assert.That(page.Fields["viewName"], Is.EqualTo("Wide"));
            Assert.That(page.PageType, Is.EqualTo("Open"));
            Assert.That(page.Settings, Is.EqualTo(new Dictionary<string, object?> { ["color"] = "red" }));
            Assert.That(page.RouteValues["slug"], Is.EqualTo("one"));
            Assert.That((page.Head.Title, page.Head.CanonicalUrl), Is.EqualTo(("Head", "/about")));
            Assert.That(page.Layout, Is.Null);
            Assert.That(page.Zones, Is.Empty);
            Assert.That(_http.Items, Does.Not.ContainKey(CmsRequestCulture.ItemKey));
        });
    }

    [Test]
    public async Task GetByUrlAsync_GivesTheHeadBuilder_ThePageItsRouteAndValues()
    {
        HttpContext? given = null;
        await _head.BuildAsync(Arg.Do<HttpContext>(c => given = c), Arg.Any<string?>(), Arg.Any<CancellationToken>());

        await Reader().GetByUrlAsync(_http, "about");
        Match("about");
        await Reader().GetByUrlAsync(_http, "about");

        Assert.Multiple(() =>
        {
            Assert.That(given!.Request.Path.Value, Is.EqualTo("/about"));
            Assert.That(given.Items[CMSRouteTransformer.PageDataItemKey], Is.SameAs(_page));
            Assert.That(given.Items[CMSRouteTransformer.PageConfigItemKey], Is.InstanceOf<PageSettings>());
            Assert.That(given.Items[CMSRouteTransformer.RouteDataItemKey], Is.InstanceOf<CMSRouteDTO>());
            Assert.That(given.Request.RouteValues["slug"], Is.EqualTo("one"));
        });
    }

    [Test]
    public async Task GetByUrlAsync_MarksTheRequestsLanguage_BeforeItReadsThePage()
    {
        _urls.Read("/fr/about").Returns(new CmsUrlPath("fr", "/about", false));
        object? marked = null;
        _urls.When(u => u.MatchAsync("/about", Arg.Any<CancellationToken>())).Do(_ => marked = _http.Items[CmsRequestCulture.ItemKey]);

        await Reader().GetByUrlAsync(_http, "/fr/about");

        Assert.That(marked, Is.EqualTo("fr"));
    }

    [Test]
    public async Task GetByUrlAsync_APageThatIsNotDelivered_IsNotThere()
    {
        Match("/missing", m => m with { MissingPageNodeId = PageId });
        Match("/code", m => m with { Page = null, PageType = null });
        Match("/typeless", m => m with { PageType = null });
        Match("/wadmin/users");
        _urls.Read("/fr/wadmin").Returns(new CmsUrlPath("fr", "/wadmin", true));
        var reader = Reader();

        foreach (var path in new[] { "/missing", "/code", "/typeless", "/wadmin/users", "/fr/wadmin", "/nowhere" })
            Assert.That(await reader.GetByUrlAsync(_http, path), Is.Null, path);

        _pageTypes.GetByNameAsync("Open", Arg.Any<CancellationToken>()).Returns((PageControllerInfo?)null);
        Assert.That(await reader.GetByUrlAsync(_http, "/about"), Is.Null, "a page the rules leave out");
        _types.Get("pages").Returns((ContentTypeDescriptor?)null);
        Assert.That(await reader.GetByUrlAsync(_http, "/about"), Is.Null, "no page type");
    }

    [Test]
    public async Task Zones_HoldTheirWidgets_ViewsAndNestedZones()
    {
        var container = Widget("Layout", new WidgetSettings { ViewName = "TwoColumns" });
        var list = Widget("Article", new WidgetSettings { ListViewName = "Cards", ViewName = "Ignored" });
        list.Metadata.DisplayMode = WidgetDisplayMode.List;
        var plain = Widget("Plain", new object());
        Zone(PageId, "Main", container, list, plain, Widget("Gone"));
        Zone(container.Id, "Left", Widget("RichText"));

        var main = (await Reader().GetByUrlAsync(_http, "/about"))!.Zones.Single();

        Assert.Multiple(() =>
        {
            Assert.That(main.Name, Is.EqualTo("Main"));
            Assert.That(main.Items.Select(i => (i.Widget, i.View, i.Display)), Is.EqualTo(new[]
            {
                ("Layout", "TwoColumns", "single"), ("Article", "Cards", "list"), ("Plain", "default", "single"),
            }), "the widget this host does not have is left out");
            Assert.That(main.Items[0].Zones.Single().Name, Is.EqualTo("Left"));
            Assert.That(main.Items[0].Zones.Single().Items.Single().Settings["text"], Is.EqualTo("RichText"));
            Assert.That(main.Items[0].Settings, Does.Not.ContainKey("key"));
            Assert.That(main.Items[2].Settings, Is.Empty);
        });
    }

    [Test]
    public async Task Zones_AZoneAVisitorMayNotView_IsLeftOut()
    {
        _zones.GetPageZoneSlotsAsync(PageId, Arg.Any<CancellationToken>()).Returns([new PageZoneSlot("Hidden", Guid.NewGuid())]);

        Assert.That((await Reader().GetByUrlAsync(_http, "/about"))!.Zones, Is.Empty);
    }

    [Test]
    public async Task Zones_AWidgetInsideItself_StopsThere()
    {
        var container = Widget("Layout");
        Zone(PageId, "Main", container);
        Zone(container.Id, "Left", container);
        _zones.GetPageZoneSlotsAsync(container.Id, Arg.Any<CancellationToken>()).Returns([]);

        var nested = (await Reader().GetByUrlAsync(_http, "/about"))!.Zones.Single().Items.Single().Zones.Single();

        Assert.That(nested.Items, Is.Empty);
    }

    [Test]
    public async Task Settings_AreInherited_FromThePageAndTheContainers()
    {
        var article = Guid.NewGuid();
        var bound = new WidgetSettings { InheritBindings = new Dictionary<string, InheritBinding> { ["ArticleId"] = new("articles", null) } };
        var container = Widget("Layout");
        Zone(PageId, "Main", container);
        Zone(container.Id, "Left", Widget("Article", bound));
        IReadOnlyList<WidgetContextFrame>? frames = null;
        _inheritance.ResolveAsync(Arg.Do<WidgetContext>(c => frames = c.Frames), bound, Arg.Any<CancellationToken>())
            .Returns(_ => { bound.ArticleId = article; return Task.CompletedTask; });

        var page = await Reader().GetByUrlAsync(_http, "/about");

        Assert.Multiple(() =>
        {
            Assert.That(page!.Zones[0].Items[0].Zones[0].Items[0].Settings["articleId"], Is.EqualTo(article));
            Assert.That(frames!.Select(f => f.Kind), Is.EqualTo(new[] { WidgetContextFrameKind.Page, WidgetContextFrameKind.Zone, WidgetContextFrameKind.Item }));
            Assert.That(frames![2].NodeId, Is.EqualTo(container.Id));
        });
        await _inheritance.Received(1).ResolveAsync(Arg.Any<WidgetContext>(), Arg.Any<WidgetConfiguration>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task ASettingAVisitorMayNotView_IsLeftOut()
    {
        Zone(PageId, "Main", Widget("RichText"));

        var page = await Reader(TestContent.DenyField("RichText/text"), TestContent.DenyField("Open/color")).GetByUrlAsync(_http, "/about");

        Assert.Multiple(() =>
        {
            Assert.That(page!.Settings, Is.Empty);
            Assert.That(page.Zones[0].Items[0].Settings.Keys, Does.Not.Contain("text").And.Contains("articleId"));
        });
    }

    [Test]
    public async Task Head_IsBuiltWithoutWhatAVisitorMayNotView()
    {
        var settings = new PageSettings { Color = "secret color", Internal = "secret" };
        Match("/about", m => m with { Configuration = settings });
        HttpContext? given = null;
        _head.BuildAsync(Arg.Do<HttpContext>(c => given = c), Arg.Any<string?>(), Arg.Any<CancellationToken>()).Returns(new PageHead());

        await Reader(TestContent.DenyField("pages/title"), TestContent.DenyField("Open/internal")).GetByUrlAsync(_http, "/about");

        var page = (PageDTO)given!.Items[CMSRouteTransformer.PageDataItemKey]!;
        var shown = (PageSettings)given.Items[CMSRouteTransformer.PageConfigItemKey]!;
        Assert.Multiple(() =>
        {
            Assert.That((page.Version.Title, page.Version.Node.Id), Is.EqualTo((string.Empty, PageId)));
            Assert.That((shown.Color, shown.Internal), Is.EqualTo(("secret color", "x")), "a denied setting is its default, even one never delivered");
            Assert.That((_page.Version.Title, settings.Internal), Is.EqualTo(("About", "secret")), "what was read is left as it is");
        });
    }

    [Test]
    public async Task APageTypeWithoutSettings_HasNone()
    {
        Match("/about", m => m with { Configuration = null });

        Assert.That((await Reader().GetByUrlAsync(_http, "/about"))!.Settings, Is.Empty);
    }

    [Test]
    public async Task Layout_HasItsOwnZones()
    {
        _layouts.ResolveForPageAsync(_page, Arg.Any<object?>(), Arg.Any<CancellationToken>()).Returns(new ResolvedPageLayout(LayoutId, "_Layout"));
        Zone(LayoutId, "Footer", Widget("RichText"));

        var layout = (await Reader().GetByUrlAsync(_http, "/about"))!.Layout!;

        Assert.Multiple(() =>
        {
            Assert.That((layout.Id, layout.View), Is.EqualTo((LayoutId, "_Layout")));
            Assert.That(layout.Zones.Single().Items.Single().Widget, Is.EqualTo("RichText"));
        });
    }

    [Test]
    public void Constructor_RequiresItsServices()
    {
        var access = TestContent.Access();
        object[] all =
        [
            _urls, Rules(), Options.Create(new AdminPathOptions()), _types, new DeliveredFieldReader(_handlers, access), access,
            _zones, _widgets, _inheritance, _layouts, _head, _site,
        ];
        var constructor = typeof(PageDeliveryReader).GetConstructors().Single();
        Assert.Multiple(() =>
        {
            for (var i = 0; i < all.Length; i++)
            {
                var arguments = all.Select((a, n) => n == i ? null : a).ToArray();
                Assert.That(() => constructor.Invoke(arguments), Throws.InnerException.TypeOf<ArgumentNullException>(), $"argument {i}");
            }
        });
    }
}
