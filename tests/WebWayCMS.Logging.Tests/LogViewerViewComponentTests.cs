using System.Security.Claims;

using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.ViewComponents;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Attributes;
using WebWayCMS.ContentZones;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Logging;
using WebWayCMS.Data.Services.Permissions;
using WebWayCMS.Interfaces;
using WebWayCMS.Tests.Shared;
using WebWayCMS.Widgets.Configuration;
using WebWayCMS.Widgets.Models;
using WebWayCMS.Widgets.ViewComponents;

namespace WebWayCMS.Widgets.Tests;

[TestFixture]
public class LogViewerViewComponentTests
{
    private const string WidgetRouteTokens = "{\"ParentPageNodeId\":\"x\"}";

    private ILogEntryStore _logs = null!;
    private LogViewerViewComponent _component = null!;
    private Guid _itemId;
    private readonly LogEntryPage _page = new([], 0);

    [SetUp]
    public void SetUp()
    {
        _logs = Substitute.For<ILogEntryStore>();
        _logs.ListAsync(Arg.Any<LogEntryQuery>(), Arg.Any<CancellationToken>()).Returns(_page);
        _component = new LogViewerViewComponent(_logs);
        var widget = WidgetComponentHarness.Attach(_component, services => services.AddSingleton<IPermissionService>(new RolePermissions()));
        widget.Hit("LogViewer", WidgetRenderMode.Admin, "default", "admin.default");
        widget.Hit("LogViewer", WidgetRenderMode.AdminList, "default", "adminlist.default");
        widget.Hit("LogViewer", WidgetRenderMode.Edit, "default", "edit.default");
        _itemId = Guid.NewGuid();
        Request("/wadmin/logs");
    }

    private void Request(string path, string query = "", params string[] roles)
    {
        _component.HttpContext.Request.Path = path;
        _component.HttpContext.Request.QueryString = new QueryString(query);
        var claims = (roles.Length == 0 ? ["Admin"] : roles).Select(r => new Claim(ClaimTypes.Role, r));
        _component.HttpContext.User = new ClaimsPrincipal(new ClaimsIdentity(claims, "Test"));
    }

    private LogViewerWidgetConfiguration List(int? pageSize = null) => new()
    {
        PageSize = pageSize,
        ZoneItemNodeId = _itemId,
        Metadata = new WidgetMetadata { DisplayMode = WidgetDisplayMode.List, AdminLabel = "L" },
    };

    private LogViewerWidgetConfiguration Single() => new() { ZoneItemNodeId = _itemId };

    private void MatchedRoute(Guid? owner, string pattern, string dataTokens = "{}", string? routeLogId = null)
    {
        _component.HttpContext.Items["CMS:RouteData"] = new CMSRouteDTO { OwningContentNodeId = owner, Pattern = pattern, DataTokensJson = dataTokens };
        if (routeLogId != null)
            _component.ViewContext.RouteData.Values["logid"] = routeLogId;
    }

    private static StoredLogEntry Stored(long id) =>
        new(id, new CmsLogEntry(DateTimeOffset.UtcNow, LogLevel.Error, "m", null, null, null, null, null, null, new Dictionary<string, string?>()));

    [Test]
    public void Constructor_NullStore_Throws() =>
        Assert.That(() => new LogViewerViewComponent(null!), Throws.ArgumentNullException);

    [Test]
    public async Task List_RendersTheFilteredPage()
    {
        MatchedRoute(Guid.NewGuid(), "/wadmin/logs");
        Request("/wadmin/logs", "?level=error&from=2026-12-11T08:00&to=bogus&q=disk&skip=-3");

        var result = await _component.InvokeAsync(List(20));

        var vm = (LogListViewModel)ViewComponentHarness.Model(result)!;
        Assert.Multiple(() =>
        {
            Assert.That(ViewComponentHarness.ViewName(result), Is.EqualTo("adminlist.default"));
            Assert.That(vm.Page, Is.SameAs(_page));
            Assert.That(vm.Filter.Level, Is.EqualTo(LogLevel.Error));
            Assert.That(vm.Filter.From, Is.EqualTo(new DateTimeOffset(2026, 12, 11, 8, 0, 0, TimeSpan.Zero)));
            Assert.That(vm.Filter.To, Is.Null);
            Assert.That(vm.Filter.Text, Is.EqualTo("disk"));
            Assert.That((vm.Skip, vm.Take), Is.EqualTo((0, 20)));
            Assert.That(vm.ListUrl, Is.EqualTo("/wadmin/logs"));
        });
        await _logs.Received(1).ListAsync(
            Arg.Is<LogEntryQuery>(q => q.MinimumLevel == LogLevel.Error && q.Text == "disk" && q.Skip == 0 && q.Take == 20 && q.To == null),
            Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task List_NoQueryOrRoute_UsesDefaults()
    {
        Request("/wadmin/logs", "?skip=x");

        var result = await _component.InvokeAsync(List());

        var vm = (LogListViewModel)ViewComponentHarness.Model(result)!;
        Assert.Multiple(() =>
        {
            Assert.That(vm.ListUrl, Is.Empty);
            Assert.That(vm.Filter, Is.EqualTo(LogFilter.None));
            Assert.That(vm.Take, Is.EqualTo(LogEntryQuery.DefaultTake));
        });
    }

    [Test]
    public async Task List_PositiveSkip_IsKept()
    {
        Request("/wadmin/logs", "?skip=100");

        var result = await _component.InvokeAsync(List());

        Assert.That(((LogListViewModel)ViewComponentHarness.Model(result)!).Skip, Is.EqualTo(100));
    }

    [Test]
    public async Task List_OwnRoute_RendersTheEntryWithTheListUrl()
    {
        var stored = Stored(42);
        _logs.GetAsync(42, Arg.Any<CancellationToken>()).Returns(stored);
        MatchedRoute(_itemId, "/wadmin/logs/entry/{logid:long}", WidgetRouteTokens, "42");

        var result = await _component.InvokeAsync(List());

        var vm = (LogDetailViewModel)ViewComponentHarness.Model(result)!;
        Assert.Multiple(() =>
        {
            Assert.That(ViewComponentHarness.ViewName(result), Is.EqualTo("admin.default"));
            Assert.That(vm.Entry, Is.SameAs(stored));
            Assert.That(vm.ListUrl, Is.EqualTo("/wadmin/logs"));
        });
    }

    [Test]
    public async Task List_OwnRouteWithoutANumericId_Lists()
    {
        MatchedRoute(_itemId, "/wadmin/logs");
        _component.ViewContext.RouteData.Values["logid"] = "abc";
        var text = await _component.InvokeAsync(List());
        _component.ViewContext.RouteData.Values["logid"] = null;
        var nullValue = await _component.InvokeAsync(List());

        Assert.Multiple(() =>
        {
            Assert.That(ViewComponentHarness.ViewName(text), Is.EqualTo("adminlist.default"));
            Assert.That(ViewComponentHarness.ViewName(nullValue), Is.EqualTo("adminlist.default"));
        });
    }

    [Test]
    public async Task List_AnotherItemsRoute_Yields()
    {
        MatchedRoute(Guid.NewGuid(), "/wadmin/logs/entry/{logid:long}", WidgetRouteTokens, "1");

        var result = await _component.InvokeAsync(List());

        Assert.That(result, Is.InstanceOf<ContentViewComponentResult>());
    }

    [Test]
    public async Task Single_OwnRoute_RendersTheEntryWithoutAListUrl_ElseNothing()
    {
        var none = await _component.InvokeAsync(Single());
        MatchedRoute(_itemId, "/wadmin/logs", WidgetRouteTokens, "5");
        var own = await _component.InvokeAsync(Single());

        Assert.Multiple(() =>
        {
            Assert.That(none, Is.InstanceOf<ContentViewComponentResult>());
            Assert.That(((LogDetailViewModel)ViewComponentHarness.Model(own)!).ListUrl, Is.Empty);
        });
        await _logs.Received(1).GetAsync(5, Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task List_OwnRoutePrefixWithoutEntrySegment_KeepsThePrefix()
    {
        MatchedRoute(_itemId, "/wadmin/logs", WidgetRouteTokens, "1");

        var result = await _component.InvokeAsync(List());

        Assert.That(((LogDetailViewModel)ViewComponentHarness.Model(result)!).ListUrl, Is.EqualTo("/wadmin/logs"));
    }

    [Test]
    public async Task EditMode_RendersTheConfigurationCard()
    {
        _component.ViewComponentContext.ViewData["ContentZone:RenderMode"] = WidgetRenderMode.Edit;
        var config = List();

        var result = await _component.InvokeAsync(config);
        var nullConfig = await _component.InvokeAsync(null!);

        Assert.Multiple(() =>
        {
            Assert.That(ViewComponentHarness.Model(result), Is.SameAs(config));
            Assert.That(ViewComponentHarness.ViewName(nullConfig), Is.EqualTo("edit.default"));
        });
        await _logs.DidNotReceiveWithAnyArgs().ListAsync(default!, default);
    }

    [Test]
    public async Task PublicPageOrNonAdmin_RendersNothing()
    {
        Request("/members");
        var publicList = await _component.InvokeAsync(List());
        var publicSingle = await _component.InvokeAsync(Single());
        Request("/wadmin/logs", "", "Editor");
        var editor = await _component.InvokeAsync(List());

        Assert.Multiple(() =>
        {
            Assert.That(publicList, Is.InstanceOf<ContentViewComponentResult>());
            Assert.That(publicSingle, Is.InstanceOf<ContentViewComponentResult>());
            Assert.That(editor, Is.InstanceOf<ContentViewComponentResult>());
        });
        await _logs.DidNotReceiveWithAnyArgs().ListAsync(default!, default);
    }

    [Test]
    public async Task GenerateRoutesAsync_OwnsTheEntryRoute()
    {
        var item = Guid.NewGuid();
        IRoutableViewComponent routable = _component;

        var routes = await routable.GenerateRoutesAsync("/wadmin/logs", item, WidgetDisplayMode.List, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(routable.ComponentName, Is.EqualTo("LogViewer"));
            Assert.That(routes.Single().Pattern, Is.EqualTo("entry/{logId:long}"));
            Assert.That(routes.Single().OwningContentNodeId, Is.EqualTo(item));
            Assert.That(routes.Single().OwningContentType, Is.EqualTo("LogViewerWidget"));
        });
    }

    [Test]
    public async Task SiteAdmin_SeesTheEntriesOfTheCurrentSiteOnly()
    {
        var site = Guid.NewGuid();
        var context = Substitute.For<WebWayCMS.Data.Services.Sites.ISiteContext>();
        context.SiteId.Returns(site);
        _component = new LogViewerViewComponent(_logs, context);
        var widget = WidgetComponentHarness.Attach(_component, services => services.AddSingleton<IPermissionService>(new RolePermissions()));
        widget.Hit("LogViewer", WidgetRenderMode.Admin, "default", "admin.default");
        widget.Hit("LogViewer", WidgetRenderMode.AdminList, "default", "adminlist.default");
        StoredLogEntry Of(long id, Guid? owner) => Stored(id) with { Entry = Stored(id).Entry with { SiteId = owner } };
        var own = Of(1, site);
        var foreign = Of(2, Guid.NewGuid());
        _logs.GetAsync(1, Arg.Any<CancellationToken>()).Returns(own);
        _logs.GetAsync(2, Arg.Any<CancellationToken>()).Returns(foreign);
        async Task<StoredLogEntry?> Detail(string id)
        {
            MatchedRoute(_itemId, "/wadmin/logs/entry/{logid:long}", WidgetRouteTokens, id);
            return ((LogDetailViewModel)ViewComponentHarness.Model(await _component.InvokeAsync(List()))!).Entry;
        }

        Request("/wadmin/logs");
        await _component.InvokeAsync(List());
        await _logs.Received(1).ListAsync(Arg.Is<LogEntryQuery>(q => q.SiteId == site), Arg.Any<CancellationToken>());
        Assert.That(await Detail("1"), Is.SameAs(own));
        Assert.That(await Detail("2"), Is.Null);
        Assert.That(await Detail("3"), Is.Null);

        context.SiteId.Returns((Guid?)null);
        Assert.That(await Detail("1"), Is.Null, "no site, no entries");

        ((ClaimsIdentity)_component.HttpContext.User.Identity!).AddClaim(new Claim("wwc:system_admin", "true"));
        Assert.That(await Detail("2"), Is.SameAs(foreign), "a system Admin sees every site");
    }
}
