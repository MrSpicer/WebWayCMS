using System.Security.Claims;

using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.ViewComponents;
using Microsoft.Extensions.DependencyInjection;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Accounts.Permissions;
using WebWayCMS.Attributes;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Permissions;
using WebWayCMS.Data.Services.Users;
using WebWayCMS.Models.Users;
using WebWayCMS.Tests.Shared;
using WebWayCMS.ViewComponents;

namespace WebWayCMS.Presentation.Tests;

[TestFixture]
public class UserRolesViewComponentTests
{
    private IUserAdminService _users = null!;
    private IPermissionRuleAdmin _rules = null!;
    private UserRolesViewComponent _component = null!;

    [SetUp]
    public void SetUp()
    {
        _users = Substitute.For<IUserAdminService>();
        _users.ListRolesAsync(Arg.Any<CancellationToken>()).Returns([new RoleSummary("Authors", 2, false)]);
        _rules = Substitute.For<IPermissionRuleAdmin>();
        _rules.GetMatrixAsync(Arg.Any<ClaimsPrincipal>(), Arg.Any<string>(), Arg.Any<PermissionMatrixTab>(), Arg.Any<PermissionRuleScope>(), Arg.Any<CancellationToken>())
            .Returns(c => new PermissionMatrix(c.ArgAt<string>(1), c.ArgAt<PermissionMatrixTab>(2), c.ArgAt<PermissionRuleScope>(3), [], [], [], []));
        _component = new UserRolesViewComponent(_users, _rules);
        var widget = WidgetComponentHarness.Attach(_component, services => services.AddSingleton<IPermissionService>(new RolePermissions()));
        widget.Hit("UserRoles", WidgetRenderMode.Admin, "default", "admin.default");
        widget.Hit("UserRoles", WidgetRenderMode.Edit, "default", "edit.default");
        Request("/wadmin/users", "Admin");
    }

    private void Request(string path, string role)
    {
        _component.HttpContext.Request.Path = path;
        _component.HttpContext.Request.QueryString = new QueryString("?a=1");
        _component.HttpContext.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Role, role)], "Test"));
    }

    [Test]
    public void Constructor_NullService_Throws()
    {
        Assert.That(() => new UserRolesViewComponent(null!), Throws.ArgumentNullException);
    }

    [Test]
    public async Task AdminPage_RendersRoles()
    {
        var result = await _component.InvokeAsync();

        var vm = (UserRolesViewModel)ViewComponentHarness.Model(result)!;
        Assert.Multiple(() =>
        {
            Assert.That(ViewComponentHarness.ViewName(result), Is.EqualTo("admin.default"));
            Assert.That(vm.Roles.Single().Name, Is.EqualTo("Authors"));
            Assert.That(vm.CurrentUrl, Is.EqualTo("/wadmin/users?a=1"));
        });
    }

    private void Query(string query) => _component.HttpContext.Request.QueryString = new QueryString(query);

    [Test]
    public async Task ARoleQuery_OpensItsMatrix_AtTheAskedTabAndScope()
    {
        Query("?role=authors&tab=fields&scope=tenant");

        var vm = (UserRolesViewModel)ViewComponentHarness.Model(await _component.InvokeAsync())!;

        Assert.Multiple(() =>
        {
            Assert.That(vm.Permissions!.Matrix.RoleName, Is.EqualTo("authors"));
            Assert.That(vm.Permissions.Matrix.Tab, Is.EqualTo(PermissionMatrixTab.Fields));
            Assert.That(vm.Permissions.Matrix.Scope, Is.EqualTo(PermissionRuleScope.Tenant));
            Assert.That(vm.Permissions.ListUrl, Is.EqualTo("/wadmin/users"));
            Assert.That(vm.Permissions.CurrentUrl, Is.EqualTo("/wadmin/users?role=authors&tab=fields&scope=tenant"));
            Assert.That(vm.Permissions.Explanation, Is.Null);
            Assert.That(vm.ListUrl, Is.EqualTo("/wadmin/users"));
        });
    }

    [Test]
    public async Task AReservedHolder_OpensItsMatrix_ButAnUnknownRoleShowsTheList()
    {
        Query("?role=Everyone");
        var everyone = (UserRolesViewModel)ViewComponentHarness.Model(await _component.InvokeAsync())!;
        Query("?role=Ghosts");
        var ghosts = (UserRolesViewModel)ViewComponentHarness.Model(await _component.InvokeAsync())!;
        Query("?role=%20");
        var blank = (UserRolesViewModel)ViewComponentHarness.Model(await _component.InvokeAsync())!;

        Assert.Multiple(() =>
        {
            Assert.That(everyone.Permissions!.Matrix.RoleName, Is.EqualTo("Everyone"));
            Assert.That(ghosts.Permissions, Is.Null);
            Assert.That(blank.Permissions, Is.Null);
        });
    }

    [Test]
    public async Task WithoutTheRuleService_ThereIsNoMatrix()
    {
        _component = new UserRolesViewComponent(_users);
        var widget = WidgetComponentHarness.Attach(_component, services => services.AddSingleton<IPermissionService>(new RolePermissions()));
        widget.Hit("UserRoles", WidgetRenderMode.Admin, "default", "admin.default");
        Request("/wadmin/users", "Admin");
        Query("?role=Authors");

        var vm = (UserRolesViewModel)ViewComponentHarness.Model(await _component.InvokeAsync())!;

        Assert.That(vm.Permissions, Is.Null);
    }

    [Test]
    public async Task AnExplainQuery_ExplainsForTheRole_OrTheUserNamed()
    {
        var request = new PermissionRequest(ContentPermissions.Edit) { ContentType = "pages" };
        _rules.RequestForAsync(ContentPermissions.Edit, PermissionTargetKind.ContentType, "pages", Arg.Any<CancellationToken>()).Returns(request);
        var explained = new PermissionExplanation(new PermissionDecision(true, PermissionDecisionReason.Rule));
        _rules.ExplainAsync(Arg.Any<ClaimsPrincipal>(), Arg.Any<PermissionExplainSubject>(), request, Arg.Any<CancellationToken>()).Returns(explained);
        var target = Uri.EscapeDataString(PermissionCellValues.Target(PermissionTargetKind.ContentType, "pages"));

        Query($"?role=Authors&explainPermission=content.edit&explainTarget={target}");
        var forRole = (UserRolesViewModel)ViewComponentHarness.Model(await _component.InvokeAsync())!;
        Query($"?role=Authors&explainUser=bob@example.com&explainPermission=content.edit&explainTarget={target}");
        await _component.InvokeAsync();

        Assert.Multiple(() =>
        {
            Assert.That(forRole.Permissions!.Explanation, Is.SameAs(explained));
            Assert.That(forRole.Permissions.ExplainPermission, Is.EqualTo("content.edit"));
            Assert.That(forRole.Permissions.ExplainTarget, Is.EqualTo("1|pages"));
            Assert.That(forRole.Permissions.ExplainUser, Is.Null);
        });
        await _rules.Received(1).ExplainAsync(Arg.Any<ClaimsPrincipal>(), new PermissionExplainSubject("Authors", null), request, Arg.Any<CancellationToken>());
        await _rules.Received(1).ExplainAsync(Arg.Any<ClaimsPrincipal>(), new PermissionExplainSubject(null, "bob@example.com"), request, Arg.Any<CancellationToken>());
    }

    [TestCase("5|")]
    [TestCase("2|pages")]
    [TestCase("2|")]
    [TestCase("nonsense")]
    public async Task AnExplainQuery_OnATargetThatCannotBeExplainedHere_IsIgnored(string target)
    {
        Query($"?role=Authors&explainPermission=content.edit&explainTarget={Uri.EscapeDataString(target)}");

        var vm = (UserRolesViewModel)ViewComponentHarness.Model(await _component.InvokeAsync())!;

        Assert.That(vm.Permissions!.Explanation, Is.Null);
        await _rules.DidNotReceiveWithAnyArgs().RequestForAsync(default!, default, default, default);
    }

    [Test]
    public async Task AFieldTarget_IsExplained()
    {
        _rules.RequestForAsync(Arg.Any<string>(), Arg.Any<PermissionTargetKind>(), Arg.Any<string?>(), Arg.Any<CancellationToken>())
            .Returns(new PermissionRequest(ContentPermissions.Edit));
        Query($"?role=Authors&explainPermission=content.edit&explainTarget={Uri.EscapeDataString("2|pages/title")}");

        await _component.InvokeAsync();

        await _rules.Received(1).RequestForAsync(ContentPermissions.Edit, PermissionTargetKind.Field, "pages/title", Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task WidgetRoute_StepsAside()
    {
        _component.HttpContext.Items["CMS:RouteData"] = new CMSRouteDTO { DataTokensJson = "{\"ParentPageNodeId\":\"x\"}" };

        var result = await _component.InvokeAsync();

        Assert.That(result, Is.InstanceOf<ContentViewComponentResult>());
    }

    [Test]
    public async Task EditMode_RendersTheCard()
    {
        _component.ViewComponentContext.ViewData["ContentZone:RenderMode"] = WidgetRenderMode.Edit;

        var result = await _component.InvokeAsync();

        Assert.That(ViewComponentHarness.ViewName(result), Is.EqualTo("edit.default"));
        await _users.DidNotReceiveWithAnyArgs().ListRolesAsync(default);
    }

    [Test]
    public async Task PublicPageOrNonAdmin_RendersNothing()
    {
        Request("/members", "Admin");
        var publicPage = await _component.InvokeAsync();
        Request("/wadmin/users", "Editor");
        var editor = await _component.InvokeAsync();

        Assert.Multiple(() =>
        {
            Assert.That(publicPage, Is.InstanceOf<ContentViewComponentResult>());
            Assert.That(editor, Is.InstanceOf<ContentViewComponentResult>());
        });
    }
}
