using System.Security.Claims;

using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewComponents;
using Microsoft.Extensions.DependencyInjection;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Admin.RecycleBin;
using WebWayCMS.Attributes;
using WebWayCMS.ContentZones;
using WebWayCMS.Controllers.Admin.Handlers;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Permissions;
using WebWayCMS.Data.Services.RecycleBin;
using WebWayCMS.Data.Services.Users;
using WebWayCMS.Presentation.Tests;
using WebWayCMS.Services.RecycleBin;
using WebWayCMS.Tests.Shared;

namespace WebWayCMS.Admin.Tests.RecycleBin;

[TestFixture]
public class RecycleBinViewComponentTests
{
    private IRecycleBinService _bin = null!;
    private RecycleBinViewComponent _component = null!;
    private RecycleBinEntryDTO _entry = null!;
    private Guid _deleter;

    [SetUp]
    public void SetUp()
    {
        _deleter = Guid.NewGuid();
        _entry = new RecycleBinEntryDTO { Id = Guid.NewGuid(), NodeId = Guid.NewGuid(), ContentTypeKey = "pages", Title = "About", DeletedBy = _deleter };
        _bin = Substitute.For<IRecycleBinService>();
        _bin.ListAsync(Arg.Any<RecycleBinListQuery>(), Arg.Any<CancellationToken>()).Returns(new RecycleBinPage([_entry], 1));
        _bin.ListContentTypesAsync(Arg.Any<CancellationToken>()).Returns(["pages", "faqs"]);
        _component = new RecycleBinViewComponent(_bin);
        Attach(withServices: true);
    }

    private void Attach(bool withServices, params string[] roles)
    {
        var widget = WidgetComponentHarness.Attach(_component, services =>
        {
            services.AddSingleton<IPermissionService>(new RolePermissions());
            if (!withServices)
                return;
            var handlers = Substitute.For<IAdminHandlerRegistry>();
            var pages = Substitute.For<IAdminCrudHandler>();
            pages.DisplayName.Returns("Page");
            handlers.GetHandler("pages").Returns(pages);
            services.AddSingleton(handlers);
            var users = Substitute.For<IUserAdminService>();
            users.GetDisplayNamesAsync(Arg.Any<IReadOnlyCollection<string>>(), Arg.Any<CancellationToken>())
                .Returns(new Dictionary<string, string> { [_deleter.ToString()] = "Ann" });
            services.AddSingleton(users);
        });
        widget.Hit("RecycleBin", WidgetRenderMode.AdminList, "default", "adminlist.default");
        widget.Hit("RecycleBin", WidgetRenderMode.Edit, "default", "edit.default");
        Request("", roles);
    }

    private void Request(string query, params string[] roles)
    {
        _component.HttpContext.Request.Path = "/wadmin/recycle-bin";
        _component.HttpContext.Request.QueryString = new QueryString(query);
        var claims = (roles.Length == 0 ? ["Admin"] : roles).Select(r => new Claim(ClaimTypes.Role, r));
        _component.HttpContext.User = new ClaimsPrincipal(new ClaimsIdentity(claims, "Test"));
    }

    private static RecycleBinWidgetConfiguration List(int? pageSize = null) => new()
    {
        PageSize = pageSize,
        ZoneItemNodeId = Guid.NewGuid(),
        Metadata = new WidgetMetadata { DisplayMode = WidgetDisplayMode.List },
    };

    [Test]
    public void Constructor_Null_Throws() => Assert.That(() => new RecycleBinViewComponent(null!), Throws.ArgumentNullException);

    [Test]
    public async Task List_RendersThePage_WithTypesNamesAndPaging()
    {
        Request("?type=pages&skip=5");

        var result = await _component.InvokeAsync(List(10));

        var vm = (RecycleBinListViewModel)ViewComponentHarness.Model(result)!;
        Assert.Multiple(async () =>
        {
            Assert.That(ViewComponentHarness.ViewName(result), Is.EqualTo("adminlist.default"));
            Assert.That(vm.Entries, Is.EqualTo(new[] { _entry }));
            Assert.That(vm.Paging, Is.EqualTo(new WebWayCMS.Models.Shared.ListPaging(5, 10, 1, 1)));
            Assert.That(vm.Types, Is.EqualTo(new[] { ("pages", "Page"), ("faqs", "faqs") }));
            Assert.That(vm.TypeName("PAGES"), Is.EqualTo("Page"));
            Assert.That(vm.TypeName("gone"), Is.EqualTo("gone"));
            Assert.That(vm.TypeFilter, Is.EqualTo("pages"));
            Assert.That(vm.DeletedByNames[_deleter.ToString()], Is.EqualTo("Ann"));
            Assert.That(vm.ListUrl, Is.EqualTo("/wadmin/recycle-bin"));
            Assert.That(vm.CurrentUrl, Is.EqualTo("/wadmin/recycle-bin?type=pages&skip=5"));
            Assert.That(vm.CanEmpty, Is.True);
            Assert.That(vm.Restoring, Is.Null);
            await _bin.Received(1).ListAsync(new RecycleBinListQuery("pages", 5, 10), Arg.Any<CancellationToken>());
        });
    }

    [Test]
    public async Task List_ARestoreThatNeedsAParent_AsksWhereItGoes()
    {
        var options = new RecycleBinRestoreOptions(true, true, []);
        _bin.GetRestoreOptionsAsync(_entry.Id, Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns(options);
        Request($"?restore={_entry.Id}&skip=x");

        var vm = (RecycleBinListViewModel)ViewComponentHarness.Model(await _component.InvokeAsync(List()))!;

        Assert.Multiple(async () =>
        {
            Assert.That(await _component.InvokeAsync(null!), Is.InstanceOf<ContentViewComponentResult>(), "no configuration: a single item");
            Assert.That(vm.Restoring, Is.SameAs(_entry));
            Assert.That(vm.RestoreOptions, Is.SameAs(options));
            Assert.That(vm.TypeFilter, Is.Null);
            await _bin.Received(1).ListAsync(new RecycleBinListQuery(null, 0, RecycleBinWidgetConfiguration.DefaultPageSize), Arg.Any<CancellationToken>());
        });
    }

    [Test]
    public async Task List_ARestoreThatNeedsNoParent_OrOfAnotherPage_AsksNothing()
    {
        _bin.GetRestoreOptionsAsync(_entry.Id, Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns(RecycleBinRestoreOptions.None);
        Request($"?restore={_entry.Id}");
        var none = (RecycleBinListViewModel)ViewComponentHarness.Model(await _component.InvokeAsync(List()))!;
        Request($"?restore={Guid.NewGuid()}");
        var elsewhere = (RecycleBinListViewModel)ViewComponentHarness.Model(await _component.InvokeAsync(List()))!;

        Assert.Multiple(() =>
        {
            Assert.That(none.Restoring, Is.Null);
            Assert.That(elsewhere.Restoring, Is.Null);
        });
    }

    [Test]
    public async Task List_WithoutUserOrHandlerServices_ShowsKeys_AndNoNames()
    {
        Attach(withServices: false);
        _entry.DeletedBy = null;

        var vm = (RecycleBinListViewModel)ViewComponentHarness.Model(await _component.InvokeAsync(List()))!;

        Assert.Multiple(() =>
        {
            Assert.That(vm.Types, Is.EqualTo(new[] { ("pages", "pages"), ("faqs", "faqs") }));
            Assert.That(vm.DeletedByNames, Is.Empty);
        });
    }

    [Test]
    public async Task List_NoNamesToLookUp_AsksNoOne()
    {
        _entry.DeletedBy = null;

        var vm = (RecycleBinListViewModel)ViewComponentHarness.Model(await _component.InvokeAsync(List()))!;

        Assert.That(vm.DeletedByNames, Is.Empty);
    }

    [Test]
    public async Task EditMode_RendersTheCard_WithoutReading()
    {
        _component.ViewComponentContext.ViewData["ContentZone:RenderMode"] = WidgetRenderMode.Edit;
        var config = List();

        var result = await _component.InvokeAsync(config);

        Assert.Multiple(() =>
        {
            Assert.That(ViewComponentHarness.ViewName(result), Is.EqualTo("edit.default"));
            Assert.That(ViewComponentHarness.Model(result), Is.SameAs(config));
            Assert.That(_bin.ReceivedCalls(), Is.Empty);
            Assert.That(config.EffectivePageSize, Is.EqualTo(RecycleBinWidgetConfiguration.DefaultPageSize));
            Assert.That(new RecycleBinWidgetConfiguration { PageSize = 900 }.EffectivePageSize, Is.EqualTo(RecycleBinWidgetConfiguration.MaxPageSize));
        });
    }

    [Test]
    public async Task NotAnAdminList_OrNoAdminUse_OrAnotherWidgetsRoute_RendersNothing()
    {
        Request("", "Member");
        var member = await _component.InvokeAsync(List());
        Request("");
        var single = await _component.InvokeAsync(new RecycleBinWidgetConfiguration());
        _component.HttpContext.Items["CMS:RouteData"] = new CMSRouteDTO { OwningContentNodeId = Guid.NewGuid(), Pattern = "/wadmin/recycle-bin/x/{id}", DataTokensJson = "{\"ParentPageNodeId\":\"x\"}" };
        var otherRoute = await _component.InvokeAsync(List());

        Assert.Multiple(() =>
        {
            Assert.That(member, Is.InstanceOf<ContentViewComponentResult>());
            Assert.That(single, Is.InstanceOf<ContentViewComponentResult>());
            Assert.That(otherRoute, Is.InstanceOf<ContentViewComponentResult>());
        });
        await _bin.DidNotReceive().ListAsync(Arg.Any<RecycleBinListQuery>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public void Routes_Action_IsUnderTheBase()
        => Assert.That(RecycleBinRoutes.Action("empty"), Is.EqualTo("/wadmin/recyclebin/empty"));
}
