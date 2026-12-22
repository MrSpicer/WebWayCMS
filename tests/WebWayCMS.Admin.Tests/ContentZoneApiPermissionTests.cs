using System.Security.Claims;

using Microsoft.AspNetCore.Mvc;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.ContentZones;
using WebWayCMS.Controllers.Api;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.Permissions;
using WebWayCMS.Models.ContentZone;
using WebWayCMS.Services;
using WebWayCMS.Services.Permissions;
using WebWayCMS.Services.Relations;

namespace WebWayCMS.Core.Tests;

/// <summary>
/// The zone editor's item endpoints: an item the user may not view is unknown, the widget settings they may not view are
/// never sent and keep their stored values, and a change to a setting they may not edit is refused.
/// </summary>
[TestFixture]
public class ContentZoneApiPermissionTests
{
    private const string Refused = "You are not allowed to change Secret.";
    private static readonly Guid Zone = Guid.NewGuid();
    private static readonly Guid ItemId = Guid.NewGuid();
    private IContentZoneService _service = null!;
    private IContentZoneModel _model = null!;
    private IItemPermissions _items = null!;
    private IContentFieldGuard _guard = null!;
    private IContentFieldAccess _access = null!;
    private ContentZoneApiController _controller = null!;

    [SetUp]
    public void SetUp()
    {
        _service = Substitute.For<IContentZoneService>();
        _model = Substitute.For<IContentZoneModel>();
        _items = Substitute.For<IItemPermissions>();
        _items.AllowsAsync(Arg.Any<ClaimsPrincipal?>(), Arg.Any<string>(), Arg.Any<Guid>(), Arg.Any<ContentVersionState?>(), Arg.Any<CancellationToken>())
            .Returns(true);
        _guard = Substitute.For<IContentFieldGuard>();
        _guard.RefusalAsync(default!, default, default, default!, default).ReturnsForAnyArgs(Refused);
        _access = Substitute.For<IContentFieldAccess>();
        _access.ForSettingsAsync(Arg.Any<string>(), Arg.Any<Guid?>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(new ContentFormFieldAccess(["Secret"], []));
        _access.KeepHiddenSettingsAsync(default!, default, default!, default!, default, default)
            .ReturnsForAnyArgs("{\"Secret\":\"stored\"}");
        var routes = Substitute.For<IRouteRegistrationService>();
        routes.TryRegisterWidgetRoutesAsync(
            Arg.Any<string>(), Arg.Any<Guid>(), Arg.Any<Guid?>(), Arg.Any<bool>(), Arg.Any<string?>(), Arg.Any<CancellationToken>())
            .Returns((true, null));
        _controller = new ContentZoneApiController(_service, _model, routes, RegistrySubstitutes.Widgets(), Substitute.For<IRelationBinder>(),
            items: _items, fieldGuard: _guard, fieldAccess: _access);
        new MvcHarness().Configure(_controller, ["Editor"]);
    }

    private static ContentZoneItemDTO Item(string json = "{\"Secret\":\"stored\",\"Heading\":\"h\"}") => new ContentZoneItemDTO
    {
        ComponentName = "X",
        ComponentPropertiesJson = json,
        IsActive = true,
        Version = new ContentVersion { Node = new ContentNode { Id = ItemId }, VersionNumber = 3 },
    }.In(Zone);

    private static object? ValueOf(object? obj, string prop) => obj?.GetType().GetProperty(prop)?.GetValue(obj);

    [Test]
    public async Task GetItem_TheUserMayNotView_IsNotFound()
    {
        _items.AllowsAsync(Arg.Any<ClaimsPrincipal?>(), ContentPermissions.View, ItemId, Arg.Any<ContentVersionState?>(), Arg.Any<CancellationToken>())
            .Returns(false);

        var result = await _controller.GetItem(ItemId, default);

        Assert.That(result, Is.InstanceOf<NotFoundObjectResult>());
        await _service.DidNotReceiveWithAnyArgs().GetItemByNodeIdAsync(default, default);
    }

    [Test]
    public async Task GetItem_LeavesOutTheSettingsTheUserMayNotView()
    {
        _service.GetItemByNodeIdAsync(ItemId, Arg.Any<CancellationToken>()).Returns(Item());

        var result = (OkObjectResult)await _controller.GetItem(ItemId, default);

        Assert.That(ValueOf(result.Value, "componentPropertiesJson"), Is.EqualTo("{\"Heading\":\"h\"}"));
        await _access.Received(1).ForSettingsAsync("contentzoneitems", ItemId, "X", Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task GetItem_NothingHidden_SendsTheSettingsAsStored()
    {
        _service.GetItemByNodeIdAsync(ItemId, Arg.Any<CancellationToken>()).Returns(Item());
        _access.ForSettingsAsync(Arg.Any<string>(), Arg.Any<Guid?>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(ContentFormFieldAccess.Open);

        var result = (OkObjectResult)await _controller.GetItem(ItemId, default);

        Assert.That(ValueOf(result.Value, "componentPropertiesJson"), Is.EqualTo("{\"Secret\":\"stored\",\"Heading\":\"h\"}"));
    }

    [Test]
    public async Task SaveItem_AnUpdate_KeepsHiddenSettings_AndAChangeItMayNotMakeIsForbidden()
    {
        var stored = Item();
        _service.GetItemByNodeIdAsync(ItemId, Arg.Any<CancellationToken>()).Returns(stored);
        var request = new SaveItemRequest { ItemId = ItemId, ZoneId = Zone, ComponentName = "X", ComponentPropertiesJson = "{}" };

        var result = await _controller.SaveItem(request, default);

        Assert.Multiple(() =>
        {
            Assert.That(result, Is.InstanceOf<ObjectResult>());
            Assert.That(((ObjectResult)result).StatusCode, Is.EqualTo(403));
            Assert.That(ValueOf(((ObjectResult)result).Value, "error"), Is.EqualTo(Refused));
        });
        await _access.Received(1).KeepHiddenSettingsAsync("contentzoneitems", ItemId, stored, "X", "{}", Arg.Any<CancellationToken>());
        await _guard.Received(1).RefusalAsync("contentzoneitems", ItemId, stored,
            Arg.Is<object>(o => o is ContentZoneItemDTO && ((ContentZoneItemDTO)o).ComponentPropertiesJson.Contains("stored")), Arg.Any<CancellationToken>());
        await _model.DidNotReceiveWithAnyArgs().UpdateItemAsync(default!, default, default);
    }

    [Test]
    public async Task SaveItem_ACreateItMayNotMake_IsForbidden()
    {
        var result = await _controller.SaveItem(new SaveItemRequest { ZoneId = Zone, ComponentName = "X", ComponentPropertiesJson = "{}" }, default);

        Assert.That(((ObjectResult)result).StatusCode, Is.EqualTo(403));
        await _access.DidNotReceiveWithAnyArgs().KeepHiddenSettingsAsync(default!, default, default!, default!, default, default);
        await _service.DidNotReceiveWithAnyArgs().AddItemAsync(default, default!, default);
    }

    [Test]
    public async Task SaveItem_AllowedChanges_AreSaved()
    {
        _guard.RefusalAsync(default!, default, default, default!, default).ReturnsForAnyArgs((string?)null);
        _service.GetItemByNodeIdAsync(ItemId, Arg.Any<CancellationToken>()).Returns(Item());
        _model.UpdateItemAsync(Arg.Any<ContentZoneItemDTO>(), Arg.Any<CancellationToken>(), Arg.Any<int?>()).Returns(true);
        _service.AddItemAsync(Zone, Arg.Any<ContentZoneItemDTO>(), Arg.Any<CancellationToken>()).Returns(Item());

        var updated = await _controller.SaveItem(new SaveItemRequest { ItemId = ItemId, ZoneId = Zone, ComponentName = "X" }, default);
        var created = await _controller.SaveItem(new SaveItemRequest { ZoneId = Zone, ComponentName = "X" }, default);

        Assert.Multiple(() =>
        {
            Assert.That(updated, Is.InstanceOf<OkObjectResult>());
            Assert.That(created, Is.InstanceOf<OkObjectResult>());
        });
    }

    [Test]
    public async Task SaveItem_AnUpdateOfAMissingItem_KeepsNothing()
    {
        _service.GetItemByNodeIdAsync(ItemId, Arg.Any<CancellationToken>()).Returns((ContentZoneItemDTO?)null);

        var result = await _controller.SaveItem(new SaveItemRequest { ItemId = ItemId, ZoneId = Zone, ComponentName = "X" }, default);

        Assert.That(result, Is.InstanceOf<NotFoundObjectResult>());
        await _access.DidNotReceiveWithAnyArgs().KeepHiddenSettingsAsync(default!, default, default!, default!, default, default);
    }
}
