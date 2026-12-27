using System.Security.Claims;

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

/// <summary>An item's rules as a grid (the zone editor's Permissions panel): opening it and saving its changed cells.</summary>
[TestFixture]
public class AdminContentPermissionsGridTests
{
    private const string Type = "contentzoneitems";
    private static readonly Guid Node = Guid.NewGuid();
    private static readonly ItemPermissionGrid Shown = new([], [], 2);
    private IPermissionRuleAdmin _admin = null!;
    private IContentAncestry _ancestry = null!;
    private AdminContentPermissionsController _controller = null!;

    [SetUp]
    public void SetUp()
    {
        var registry = Substitute.For<IAdminHandlerRegistry>();
        var handler = Substitute.For<IAdminCrudHandler>();
        handler.IsContentType.Returns(true);
        registry.GetHandler(Type).Returns(handler);
        _admin = Substitute.For<IPermissionRuleAdmin>();
        _admin.GetItemGridAsync(Arg.Any<ClaimsPrincipal>(), Node, Arg.Any<IReadOnlyList<ItemPermissionColumn>>(), Arg.Any<CancellationToken>())
            .Returns(Shown);
        var items = Substitute.For<IItemPermissions>();
        items.AllowsAsync(Arg.Any<ClaimsPrincipal?>(), ContentPermissions.View, Node, null, Arg.Any<CancellationToken>()).Returns(true);
        items.LabelsAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(new Dictionary<Guid, ContentItemLabel> { [Node] = new(Type, "Hero") });
        _ancestry = Substitute.For<IContentAncestry>();
        _ancestry.DescendantsAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>()).Returns(Array.Empty<Guid>());
        _controller = new AdminContentPermissionsController(
            registry, _admin, Substitute.For<IPermissionRuleService>(), items, Substitute.For<IUserAdminService>(), _ancestry);
        new MvcHarness().Configure(_controller, ["Admin"]);
    }

    private static ItemPermissionCellsRequest Cells(params (string? Role, string? Permission, string? Effect)[] cells)
        => new() { Cells = cells.Select(c => new ItemPermissionCellInput { Role = c.Role, Permission = c.Permission, Effect = c.Effect }).ToList() };

    [TestCase(false)]
    [TestCase(true)]
    public async Task Grid_ShowsTheItemsGrid_WithTheColumnsOfItsKind(bool isContainer)
    {
        if (isContainer)
            _ancestry.DescendantsAsync(Arg.Is<IReadOnlyCollection<Guid>>(ids => ids.Single() == Node), Arg.Any<CancellationToken>())
                .Returns(new[] { Guid.NewGuid() });

        var view = (PartialViewResult)await _controller.Grid(Type, Node, default);

        var vm = (ItemPermissionGridViewModel)view.Model!;
        Assert.Multiple(() =>
        {
            Assert.That(view.ViewName, Is.EqualTo(AdminContentPermissionsController.GridViewPath));
            Assert.That((vm.ContentType, vm.NodeId, vm.Grid, vm.Result), Is.EqualTo((Type, Node, Shown, (PermissionChangeResult?)null)));
        });
        await _admin.Received(1).GetItemGridAsync(Arg.Any<ClaimsPrincipal>(), Node,
            Arg.Is<IReadOnlyList<ItemPermissionColumn>>(c => c.Any(x => x.Permission == ContentPermissions.Create) == isContainer),
            Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task SaveGrid_SetsTheChangedCells_AndShowsTheGridWithTheResult()
    {
        var result = new PermissionChangeResult(2, ["Refused."]);
        IReadOnlyList<ItemPermissionCellChange>? saved = null;
        _admin.SetItemCellsAsync(Arg.Any<ClaimsPrincipal>(), Node, Arg.Do<IReadOnlyList<ItemPermissionCellChange>>(c => saved = c), Arg.Any<CancellationToken>())
            .Returns(result);

        var view = (PartialViewResult)await _controller.SaveGrid(Type, Node,
            Cells(("Editor", "content.view", "Allow"), ("Editor", "content.edit", "Deny"), ("Admin", "*", ""), ("Admin", "content.move", null)), default);

        Assert.Multiple(() =>
        {
            Assert.That(((ItemPermissionGridViewModel)view.Model!).Result, Is.SameAs(result));
            Assert.That(saved, Is.EqualTo(new ItemPermissionCellChange[]
            {
                new("Editor", "content.view", PermissionEffect.Allow), new("Editor", "content.edit", PermissionEffect.Deny),
                new("Admin", "*", null), new("Admin", "content.move", null),
            }));
        });
    }

    [Test]
    public async Task SaveGrid_ABodyThatCannotBeRead_IsABadRequest_AndSavesNothing()
    {
        ItemPermissionCellsRequest?[] bad =
        [
            null, new(), Cells(), new() { Cells = [null!] }, Cells((" ", "content.view", "Allow")), Cells(("Editor", null, "Allow")),
            Cells(("Editor", "content.view", "Maybe")),
        ];

        foreach (var request in bad)
            Assert.That(await _controller.SaveGrid(Type, Node, request, default), Is.InstanceOf<BadRequestObjectResult>());
        await _admin.DidNotReceiveWithAnyArgs().SetItemCellsAsync(default!, default, default!, default);
    }

    [Test]
    public async Task Grid_AndSave_AreNotFound_ForAnItemTheUserMayNotView_OrWithoutAGrid()
    {
        var hidden = Guid.NewGuid();
        var notShown = await _controller.Grid(Type, hidden, default);
        var notSaved = await _controller.SaveGrid(Type, hidden, Cells(("Editor", "content.view", "Allow")), default);
        _admin.GetItemGridAsync(default!, default, default!, default).ReturnsForAnyArgs((ItemPermissionGrid?)null);

        Assert.Multiple(async () =>
        {
            Assert.That(notShown, Is.InstanceOf<NotFoundResult>());
            Assert.That(notSaved, Is.InstanceOf<NotFoundResult>());
            Assert.That(await _controller.Grid(Type, Node, default), Is.InstanceOf<NotFoundResult>());
        });
        await _admin.DidNotReceiveWithAnyArgs().SetItemCellsAsync(default!, default, default!, default);
    }
}
