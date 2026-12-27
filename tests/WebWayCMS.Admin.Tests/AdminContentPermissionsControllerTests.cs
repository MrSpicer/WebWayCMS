using System.Security.Claims;

using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Accounts.Permissions;
using WebWayCMS.Controllers.Admin;
using WebWayCMS.Controllers.Admin.Handlers;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Permissions;
using WebWayCMS.Data.Services.Users;
using WebWayCMS.Models.Permissions;

namespace WebWayCMS.Core.Tests;

/// <summary>An item's Permissions screen: its rules, adding and removing one, and explaining.</summary>
[TestFixture]
public class AdminContentPermissionsControllerTests
{
    private static readonly Guid Node = Guid.NewGuid();
    private IAdminHandlerRegistry _registry = null!;
    private IPermissionRuleAdmin _admin = null!;
    private IPermissionRuleService _rules = null!;
    private IItemPermissions _items = null!;
    private IUserAdminService _users = null!;
    private IContentAncestry _ancestry = null!;
    private AdminContentPermissionsController _controller = null!;

    [SetUp]
    public void SetUp()
    {
        _registry = Substitute.For<IAdminHandlerRegistry>();
        var pages = Substitute.For<IAdminCrudHandler>();
        pages.IsContentType.Returns(true);
        _registry.GetHandler("pages").Returns(pages);
        _admin = Substitute.For<IPermissionRuleAdmin>();
        _rules = Substitute.For<IPermissionRuleService>();
        _items = Substitute.For<IItemPermissions>();
        _items.AllowsAsync(Arg.Any<ClaimsPrincipal?>(), ContentPermissions.View, Node, null, Arg.Any<CancellationToken>()).Returns(true);
        _items.LabelsAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(new Dictionary<Guid, ContentItemLabel> { [Node] = new("pages", "About") });
        _users = Substitute.For<IUserAdminService>();
        _users.ListRolesAsync(Arg.Any<CancellationToken>()).Returns([new RoleSummary("Editor", 1, true)]);
        _ancestry = Substitute.For<IContentAncestry>();
        _ancestry.DescendantsAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>()).Returns(Array.Empty<Guid>());
        _controller = new AdminContentPermissionsController(_registry, _admin, _rules, _items, _users, _ancestry);
        new MvcHarness().Configure(_controller, ["Admin"]);
        _controller.HttpContext.Request.Path = "/wadmin/pages/permissions/x";
        _controller.HttpContext.Request.QueryString = new QueryString("?a=1");
    }

    [Test]
    public void Constructor_NullArguments_Throw()
    {
        Assert.Multiple(() =>
        {
            Assert.That(() => new AdminContentPermissionsController(null!, _admin, _rules, _items, _users, _ancestry), Throws.ArgumentNullException);
            Assert.That(() => new AdminContentPermissionsController(_registry, null!, _rules, _items, _users, _ancestry), Throws.ArgumentNullException);
            Assert.That(() => new AdminContentPermissionsController(_registry, _admin, null!, _items, _users, _ancestry), Throws.ArgumentNullException);
            Assert.That(() => new AdminContentPermissionsController(_registry, _admin, _rules, null!, _users, _ancestry), Throws.ArgumentNullException);
            Assert.That(() => new AdminContentPermissionsController(_registry, _admin, _rules, _items, null!, _ancestry), Throws.ArgumentNullException);
            Assert.That(() => new AdminContentPermissionsController(_registry, _admin, _rules, _items, _users, null!), Throws.ArgumentNullException);
        });
    }

    [Test]
    public async Task Index_ShowsTheItemsRules_AndTheHolders()
    {
        var rule = new PermissionRuleDTO { Id = Guid.NewGuid(), RoleName = "Editor", NodeId = Node };
        _rules.ListItemRulesAsync(Node, Arg.Any<CancellationToken>()).Returns([rule]);

        var view = (ViewResult)await _controller.Index("pages", Node, null, null, null, default);

        var vm = (ItemPermissionsViewModel)view.Model!;
        Assert.Multiple(() =>
        {
            Assert.That(view.ViewName, Is.EqualTo(AdminContentPermissionsController.ViewPath));
            Assert.That((vm.ContentType, vm.NodeId, vm.Title), Is.EqualTo(("pages", Node, "About")));
            Assert.That(vm.Rules, Is.EqualTo(new[] { rule }));
            Assert.That(vm.Holders, Is.EqualTo(new[] { "Editor", PermissionHolders.SignedIn, PermissionHolders.Everyone }));
            Assert.That(vm.Explanation, Is.Null);
            Assert.That(vm.CurrentUrl, Is.EqualTo("/wadmin/pages/permissions/x?a=1"));
        });
        await _admin.DidNotReceiveWithAnyArgs().ExplainAsync(default!, default!, default!, default);
    }

    [Test]
    public async Task Index_Explains_OnTheItemsRequest()
    {
        var request = new PermissionRequest(ContentPermissions.Edit) { NodeId = Node };
        _items.RequestForAsync(ContentPermissions.Edit, Node, null, Arg.Any<CancellationToken>()).Returns(request);
        var explained = new PermissionExplanation(new PermissionDecision(false, PermissionDecisionReason.NoRule));
        _admin.ExplainAsync(Arg.Any<ClaimsPrincipal>(), new PermissionExplainSubject("Editor", "bob@example.com"), request, Arg.Any<CancellationToken>())
            .Returns(explained);

        var vm = (ItemPermissionsViewModel)((ViewResult)await _controller.Index("pages", Node, "Editor", "bob@example.com", " content.edit ", default)).Model!;
        var unknown = (ItemPermissionsViewModel)((ViewResult)await _controller.Index("pages", Node, "Editor", null, "content.view", default)).Model!;

        Assert.Multiple(() =>
        {
            Assert.That(vm.Explanation, Is.SameAs(explained));
            Assert.That((vm.ExplainRole, vm.ExplainUser, vm.ExplainPermission), Is.EqualTo(("Editor", "bob@example.com", " content.edit ")));
            Assert.That(unknown.Explanation, Is.Null, "no request for the item");
        });
    }

    [Test]
    public async Task EveryAction_IsNotFound_ForAnItemTheUserMayNotView_OrOfAnotherType()
    {
        var hidden = Guid.NewGuid();
        var other = Guid.NewGuid();
        _items.AllowsAsync(Arg.Any<ClaimsPrincipal?>(), ContentPermissions.View, other, null, Arg.Any<CancellationToken>()).Returns(true);
        _items.LabelsAsync(Arg.Is<IReadOnlyCollection<Guid>>(ids => ids.Contains(other)), Arg.Any<CancellationToken>())
            .Returns(new Dictionary<Guid, ContentItemLabel> { [other] = new("faqs", "Q") });
        var gone = Guid.NewGuid();
        _items.AllowsAsync(Arg.Any<ClaimsPrincipal?>(), ContentPermissions.View, gone, null, Arg.Any<CancellationToken>()).Returns(true);
        _items.LabelsAsync(Arg.Is<IReadOnlyCollection<Guid>>(ids => ids.Contains(gone)), Arg.Any<CancellationToken>())
            .Returns(new Dictionary<Guid, ContentItemLabel>());

        Assert.Multiple(async () =>
        {
            Assert.That(await _controller.Index("pages", hidden, null, null, null, default), Is.InstanceOf<NotFoundResult>());
            Assert.That(await _controller.Index("pages", other, null, null, null, default), Is.InstanceOf<NotFoundResult>());
            Assert.That(await _controller.Index("pages", gone, null, null, null, default), Is.InstanceOf<NotFoundResult>());
            Assert.That(await _controller.Index("cmsroutes", Node, null, null, null, default), Is.InstanceOf<NotFoundResult>());
            Assert.That(await _controller.Add("pages", hidden, "Editor", "content.view", PermissionEffect.Allow,
                PermissionItemCoverage.Item, false, default), Is.InstanceOf<NotFoundResult>());
            Assert.That(await _controller.Remove("pages", hidden, Guid.NewGuid(), default), Is.InstanceOf<NotFoundResult>());
        });
        await _admin.DidNotReceiveWithAnyArgs().AddRuleAsync(default!, default!, default);
        await _admin.DidNotReceiveWithAnyArgs().RemoveRuleAsync(default!, default, default, default);
    }

    [Test]
    public async Task Add_AddsAnItemRuleAtTheSiteScope_AndFlashes()
    {
        _admin.AddRuleAsync(Arg.Any<ClaimsPrincipal>(), Arg.Any<PermissionRuleDTO>(), Arg.Any<CancellationToken>())
            .Returns((true, (string?)null), (false, "Refused."));

        var redirect = (RedirectToActionResult)await _controller.Add("pages", Node, "Editor", " content.edit ", PermissionEffect.Deny,
            PermissionItemCoverage.Descendants, true, default);
        var added = _controller.TempData["Success"];
        await _controller.Add("pages", Node, null, null, PermissionEffect.Allow, PermissionItemCoverage.Item, false, default);

        Assert.Multiple(() =>
        {
            Assert.That(redirect.ActionName, Is.EqualTo(nameof(AdminContentPermissionsController.Index)));
            Assert.That(redirect.RouteValues!["nodeId"], Is.EqualTo(Node));
            Assert.That(added, Is.EqualTo(AdminContentPermissionsController.RuleAddedMessage));
            Assert.That(_controller.TempData["Error"], Is.EqualTo("Refused."));
        });
        await _admin.Received(1).AddRuleAsync(Arg.Any<ClaimsPrincipal>(), new PermissionRuleDTO
        {
            RoleName = "Editor", Permission = "content.edit", Effect = PermissionEffect.Deny, Scope = PermissionRuleScope.Site,
            TargetKind = PermissionTargetKind.Item, NodeId = Node, Coverage = PermissionItemCoverage.Descendants, OwnContentOnly = true,
        }, Arg.Any<CancellationToken>());
        await _admin.Received(1).AddRuleAsync(Arg.Any<ClaimsPrincipal>(), Arg.Is<PermissionRuleDTO>(r => r.RoleName == "" && r.Permission == ""),
            Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Add_TakesTheConditions_ABlankOneMeansAny()
    {
        _admin.AddRuleAsync(Arg.Any<ClaimsPrincipal>(), Arg.Any<PermissionRuleDTO>(), Arg.Any<CancellationToken>()).Returns((true, (string?)null));

        await _controller.Add("pages", Node, "Editor", "content.edit", PermissionEffect.Allow, PermissionItemCoverage.Item, false, default,
            " fr ", " vip ", ContentVersionState.InReview);
        await _controller.Add("pages", Node, "Editor", "content.edit", PermissionEffect.Allow, PermissionItemCoverage.Item, false, default, " ", "");

        await _admin.Received(1).AddRuleAsync(Arg.Any<ClaimsPrincipal>(),
            Arg.Is<PermissionRuleDTO>(r => r.Culture == "fr" && r.Segment == "vip" && r.VersionState == ContentVersionState.InReview),
            Arg.Any<CancellationToken>());
        await _admin.Received(1).AddRuleAsync(Arg.Any<ClaimsPrincipal>(),
            Arg.Is<PermissionRuleDTO>(r => r.Culture == null && r.Segment == null && r.VersionState == null),
            Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Remove_RemovesTheItemsRule_AndFlashes()
    {
        var id = Guid.NewGuid();
        _admin.RemoveRuleAsync(Arg.Any<ClaimsPrincipal>(), id, Node, Arg.Any<CancellationToken>()).Returns((true, (string?)null), (false, "Refused."));

        await _controller.Remove("pages", Node, id, default);
        var removed = _controller.TempData["Success"];
        await _controller.Remove("pages", Node, id, default);

        Assert.Multiple(() =>
        {
            Assert.That(removed, Is.EqualTo(AdminContentPermissionsController.RuleRemovedMessage));
            Assert.That(_controller.TempData["Error"], Is.EqualTo("Refused."));
        });
    }
}
