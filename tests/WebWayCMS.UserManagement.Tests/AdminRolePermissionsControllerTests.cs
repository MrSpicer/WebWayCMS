using System.Security.Claims;

using Microsoft.AspNetCore.Mvc;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Accounts.Permissions;
using WebWayCMS.Controllers.Admin;
using WebWayCMS.Core.Tests;
using WebWayCMS.Data.Models;
using WebWayCMS.Models.Users;

namespace WebWayCMS.UserManagement.Tests;

[TestFixture]
public class AdminRolePermissionsControllerTests
{
    private IPermissionRuleAdmin _rules = null!;
    private AdminRolePermissionsController _controller = null!;

    [SetUp]
    public void SetUp()
    {
        _rules = Substitute.For<IPermissionRuleAdmin>();
        _controller = new AdminRolePermissionsController(_rules);
        new MvcHarness().Configure(_controller, ["Admin"]);
    }

    private static string Cell(string permission, PermissionEffect? effect, string key = "pages")
        => PermissionCellValues.Cell(permission, PermissionTargetKind.ContentType, key, effect);

    [Test]
    public void Constructor_Null_Throws()
        => Assert.That(() => new AdminRolePermissionsController(null!), Throws.ArgumentNullException);

    [Test]
    public async Task CopyRole_FlashesWhatWasCopied_AndWhatWasLeftOut()
    {
        _rules.CopyRoleAsync(Arg.Any<ClaimsPrincipal>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(new PermissionCopyResult(true, null, 3), new PermissionCopyResult(true, null, 2, 1),
                new PermissionCopyResult(false, "That role exists."));

        var redirect = (LocalRedirectResult)await _controller.CopyRole(" Writers ", " Authors ", "/wadmin/roles?x=1", default);
        var all = _controller.TempData["Success"];
        await _controller.CopyRole("Writers", "Authors", null, default);
        var some = _controller.TempData["Success"];
        await _controller.CopyRole("Writers", "Authors", null, default);

        Assert.Multiple(() =>
        {
            Assert.That(redirect.Url, Is.EqualTo("/wadmin/roles?x=1"));
            Assert.That(all, Is.EqualTo(string.Format(AdminRolePermissionsController.CopiedMessage, "Authors", 3, "Writers")));
            Assert.That(some, Is.EqualTo(string.Format(AdminRolePermissionsController.CopiedLeftOutMessage, "Authors", 2, "Writers", 1)));
            Assert.That(_controller.TempData["Error"], Is.EqualTo("That role exists."));
        });
    }

    [Test]
    public async Task CopyRole_WithoutASource_IsRefused()
    {
        var redirect = (LocalRedirectResult)await _controller.CopyRole(" ", "Authors", "https://evil.example/", default);

        Assert.Multiple(() =>
        {
            Assert.That(redirect.Url, Is.EqualTo(UserManagementRoutes.RolesPagePath));
            Assert.That(_controller.TempData["Error"], Is.EqualTo(AdminRolePermissionsController.NoRoleMessage));
        });
        await _rules.DidNotReceiveWithAnyArgs().CopyRoleAsync(default!, default!, default!, default);
    }

    [Test]
    public async Task CopyRole_ANullNewName_IsPassedOnAsEmpty()
    {
        _rules.CopyRoleAsync(Arg.Any<ClaimsPrincipal>(), "Writers", "", Arg.Any<CancellationToken>())
            .Returns(new PermissionCopyResult(false, "A role needs a name."));

        await _controller.CopyRole("Writers", null, null, default);

        Assert.That(_controller.TempData["Error"], Is.EqualTo("A role needs a name."));
    }

    [Test]
    public async Task SaveCells_SendsOnlyTheCellsThatChanged()
    {
        IReadOnlyList<PermissionCellChange>? sent = null;
        _rules.SetCellsAsync(Arg.Any<ClaimsPrincipal>(), "Writers", PermissionRuleScope.Tenant,
                Arg.Do<IReadOnlyList<PermissionCellChange>>(c => sent = c), Arg.Any<CancellationToken>())
            .Returns(new PermissionChangeResult(2, []));

        await _controller.SaveCells("Writers", "tenant",
            [Cell("content.edit", PermissionEffect.Allow), Cell("content.view", null), Cell("content.delete", PermissionEffect.Deny), "junk"],
            [Cell("CONTENT.EDIT", null), Cell("content.view", null), Cell("content.view", PermissionEffect.Allow), "junk"],
            null, default);

        Assert.Multiple(() =>
        {
            Assert.That(sent, Is.EqualTo(new[]
            {
                new PermissionCellChange("content.edit", PermissionTargetKind.ContentType, "pages", PermissionEffect.Allow),
                new PermissionCellChange("content.delete", PermissionTargetKind.ContentType, "pages", PermissionEffect.Deny),
            }));
            Assert.That(_controller.TempData["Success"], Is.EqualTo(string.Format(AdminRolePermissionsController.SavedMessage, 2)));
        });
    }

    [Test]
    public async Task SaveCells_FlashesTheFirstRefusal()
    {
        _rules.SetCellsAsync(Arg.Any<ClaimsPrincipal>(), "Writers", PermissionRuleScope.Site, Arg.Any<IReadOnlyList<PermissionCellChange>>(), Arg.Any<CancellationToken>())
            .Returns(new PermissionChangeResult(1, ["First.", "Second."]));

        await _controller.SaveCells("Writers", null, null, null, null, default);

        Assert.That(_controller.TempData["Error"], Is.EqualTo("First."));
    }

    [Test]
    public async Task SaveCells_WithoutARole_IsRefused()
    {
        await _controller.SaveCells(null, null, [], [], null, default);

        Assert.That(_controller.TempData["Error"], Is.EqualTo(AdminRolePermissionsController.NoRoleMessage));
        await _rules.DidNotReceiveWithAnyArgs().SetCellsAsync(default!, default!, default, default!, default);
    }

    [Test]
    public async Task AddRule_BuildsTheRuleFromTheForm()
    {
        PermissionRuleDTO? sent = null;
        _rules.AddRuleAsync(Arg.Any<ClaimsPrincipal>(), Arg.Do<PermissionRuleDTO>(r => sent = r), Arg.Any<CancellationToken>())
            .Returns((true, (string?)null), (false, "Refused."));

        await _controller.AddRule("Writers", "global", " content.edit ", PermissionCellValues.Target(PermissionTargetKind.Field, "pages/title"),
            PermissionEffect.Deny, true, " fr ", " b ", ContentVersionState.Draft, null, default);
        var added = _controller.TempData["Success"];
        await _controller.AddRule(null, null, null, PermissionCellValues.Target(PermissionTargetKind.Everything, null),
            PermissionEffect.Allow, false, " ", null, null, null, default);

        Assert.Multiple(() =>
        {
            Assert.That(added, Is.EqualTo(AdminRolePermissionsController.RuleAddedMessage));
            Assert.That(_controller.TempData["Error"], Is.EqualTo("Refused."));
            Assert.That(sent, Is.EqualTo(new PermissionRuleDTO
            {
                RoleName = "", Permission = "", Effect = PermissionEffect.Allow, Scope = PermissionRuleScope.Site,
                TargetKind = PermissionTargetKind.Everything,
            }));
        });
        await _rules.Received(1).AddRuleAsync(Arg.Any<ClaimsPrincipal>(), new PermissionRuleDTO
        {
            RoleName = "Writers", Permission = "content.edit", Effect = PermissionEffect.Deny, Scope = PermissionRuleScope.System,
            TargetKind = PermissionTargetKind.Field, TargetKey = "pages/title", OwnContentOnly = true, Culture = "fr", Segment = "b",
            VersionState = ContentVersionState.Draft,
        }, Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task AddRule_ABadOrItemTarget_IsRefused()
    {
        await _controller.AddRule("Writers", null, "content.edit", "nonsense", PermissionEffect.Allow, false, null, null, null, null, default);
        var bad = _controller.TempData["Error"];
        await _controller.AddRule("Writers", null, "content.edit", PermissionCellValues.Target(PermissionTargetKind.Item, null),
            PermissionEffect.Allow, false, null, null, null, null, default);

        Assert.Multiple(() =>
        {
            Assert.That(bad, Is.EqualTo(AdminRolePermissionsController.BadTargetMessage));
            Assert.That(_controller.TempData["Error"], Is.EqualTo(AdminRolePermissionsController.BadTargetMessage));
        });
        await _rules.DidNotReceiveWithAnyArgs().AddRuleAsync(default!, default!, default);
    }

    [Test]
    public async Task RemoveRule_FlashesTheOutcome()
    {
        var id = Guid.NewGuid();
        _rules.RemoveRuleAsync(Arg.Any<ClaimsPrincipal>(), id, null, Arg.Any<CancellationToken>())
            .Returns((true, (string?)null), (false, "Refused."));

        await _controller.RemoveRule(id, null, default);
        var removed = _controller.TempData["Success"];
        await _controller.RemoveRule(id, null, default);

        Assert.Multiple(() =>
        {
            Assert.That(removed, Is.EqualTo(AdminRolePermissionsController.RuleRemovedMessage));
            Assert.That(_controller.TempData["Error"], Is.EqualTo("Refused."));
        });
    }
}
