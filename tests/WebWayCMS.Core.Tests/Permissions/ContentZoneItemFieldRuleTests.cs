using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Attributes;
using WebWayCMS.ContentZones;
using WebWayCMS.Controllers.Admin.Handlers;
using WebWayCMS.Core.Tests.Inheritance;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.ContentTypes;
using WebWayCMS.Data.Services.Permissions;
using WebWayCMS.Forms;
using WebWayCMS.Models.ContentZone;
using WebWayCMS.Models.Shared;
using WebWayCMS.Services;
using WebWayCMS.Services.ContentWriting;
using WebWayCMS.Services.Permissions;
using WebWayCMS.Services.Relations;

namespace WebWayCMS.Core.Tests.Permissions;

/// <summary>
/// The zone item handler (admin CRUD, MCP) keeps the stored values of widget settings the actor may not view, and stops a
/// create, edit or restore that changes a setting they may not edit.
/// </summary>
[TestFixture]
public class ContentZoneItemFieldRuleTests
{
    private const string Refused = "You are not allowed to change Heading.";
    private IContentZoneService _service = null!;
    private IContentStore<ContentZoneItemDTO> _itemStore = null!;
    private IContentStore<ContentZoneDTO> _zoneStore = null!;
    private IContentFieldGuard _guard = null!;
    private IContentFieldAccess _access = null!;
    private ContentZoneModel _model = null!;
    private IServiceProvider _services = null!;

    [SetUp]
    public void SetUp()
    {
        _service = Substitute.For<IContentZoneService>();
        _itemStore = Substitute.For<IContentStore<ContentZoneItemDTO>>();
        var registry = InheritanceTestSupport.Widgets();
        registry.ValidateConfiguration(Arg.Any<string>(), Arg.Any<object>(), Arg.Any<WidgetDisplayMode?>()).Returns(new List<string>());
        registry.ValidateConfiguration(Arg.Any<string>(), Arg.Any<object>(), Arg.Any<WidgetDisplayMode?>(), Arg.Any<IReadOnlyCollection<string>>()).Returns(new List<string>());
        var binder = Substitute.For<IRelationBinder>();
        binder.ValidateAsync(Arg.Any<object>(), Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns((AdminSaveResult?)null);
        binder.ValidateAsync(Arg.Any<object>(), Arg.Any<string>(), Arg.Any<IReadOnlyCollection<string>>(), Arg.Any<CancellationToken>()).Returns((AdminSaveResult?)null);
        _zoneStore = Substitute.For<IContentStore<ContentZoneDTO>>();
        _model = new ContentZoneModel(_service, _zoneStore, _itemStore, registry,
            Substitute.For<IRouteRegistrationService>(), Substitute.For<IWidgetSlotDiscovery>(),
            new ContentWriteServices(Substitute.For<IChangeSetScope>(), binder, TestSupport.PassThroughDeletes()));

        _guard = Substitute.For<IContentFieldGuard>();
        _guard.RefusalAsync(default!, default, default, default!, default).ReturnsForAnyArgs(Refused);
        _access = Substitute.For<IContentFieldAccess>();
        _access.KeepHiddenSettingsAsync(default!, default, default!, default!, default, default)
            .ReturnsForAnyArgs(c => "{\"Heading\":\"kept\"}");
        var contentTypes = InheritanceTestSupport.ContentTypes();
        var relations = InheritanceTestSupport.Relations();
        _services = Substitute.For<IServiceProvider>();
        _services.GetService(typeof(IContentTypeRegistry)).Returns(contentTypes);
        _services.GetService(typeof(ContentRelationRegistry)).Returns(relations);
        _services.GetService(typeof(IContentFieldGuard)).Returns(_guard);
        _services.GetService(typeof(IContentFieldAccess)).Returns(_access);
        _service.GetParentPageNodeForZoneAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(Guid.NewGuid());
        _service.GetOwnedSlotsWithItemsAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(new List<string>());
    }

    private static ContentZoneItemDTO Item(Guid nodeId, string json = "{}")
        => new ContentZoneItemDTO
        {
            ComponentName = "Topic",
            ComponentPropertiesJson = json,
            IsActive = true,
            Version = new ContentVersion { Id = Guid.NewGuid(), Node = new ContentNode { Id = nodeId }, VersionNumber = 2 }
        }.In(Guid.NewGuid());

    [Test]
    public async Task Update_KeepsHiddenSettings_ThenStopsOnARefusal()
    {
        var nodeId = Guid.NewGuid();
        var stored = Item(nodeId, "{\"Heading\":\"kept\"}");
        _itemStore.GetCurrentDraftAsync(nodeId, Arg.Any<CancellationToken>()).Returns(stored);
        var vm = new ContentZoneItemUpsertViewModel { NodeId = nodeId, ComponentName = "Topic", IsActive = true, ComponentPropertiesJson = "{}" };

        var result = await new ContentZoneItemModel(_model, _services).SaveUpsertAsync(vm);

        Assert.Multiple(() =>
        {
            Assert.That(result.Success, Is.False);
            Assert.That(result.ErrorMessage, Is.EqualTo(Refused));
            Assert.That(vm.ComponentPropertiesJson, Is.EqualTo("{\"Heading\":\"kept\"}"));
        });
        await _access.Received(1).KeepHiddenSettingsAsync("contentzoneitems", nodeId, stored, "Topic", "{}", Arg.Any<CancellationToken>());
        await _guard.Received(1).RefusalAsync("contentzoneitems", nodeId, stored,
            Arg.Is<object>(o => o is ContentZoneItemDTO && ((ContentZoneItemDTO)o).ComponentPropertiesJson.Contains("kept")), Arg.Any<CancellationToken>());
        await _service.DidNotReceiveWithAnyArgs().UpdateItemAsync(default!, default, default);
    }

    [Test]
    public async Task Update_IsSaved_WhenNothingIsRefused()
    {
        var nodeId = Guid.NewGuid();
        _itemStore.GetCurrentDraftAsync(nodeId, Arg.Any<CancellationToken>()).Returns(Item(nodeId));
        _service.UpdateItemAsync(Arg.Any<ContentZoneItemDTO>(), Arg.Any<CancellationToken>(), Arg.Any<int?>()).Returns(true);
        _guard.RefusalAsync(default!, default, default, default!, default).ReturnsForAnyArgs((string?)null);

        var result = await new ContentZoneItemModel(_model, _services).SaveUpsertAsync(
            new ContentZoneItemUpsertViewModel { NodeId = nodeId, ComponentName = "Topic", IsActive = true, ComponentPropertiesJson = "{}" });

        Assert.That(result.Success, Is.True);
    }

    [Test]
    public async Task Create_StopsOnARefusal_NothingAdded()
    {
        var zone = Guid.NewGuid();
        _zoneStore.GetCurrentDraftAsync(zone, Arg.Any<CancellationToken>())
            .Returns(new ContentZoneDTO { Version = new ContentVersion { Node = new ContentNode { Id = zone } } });
        var vm = new ContentZoneItemUpsertViewModel { ComponentName = "Topic", ComponentPropertiesJson = "{\"Heading\":\"h\"}", IsActive = true };
        RelationProperties.Write(vm, [new RelationValue(nameof(ContentZoneItemUpsertViewModel.ContentZoneNodeId), zone, 0, string.Empty)]);

        var result = await new ContentZoneItemModel(_model, _services).SaveUpsertAsync(vm);

        Assert.That(result.ErrorMessage, Is.EqualTo(Refused));
        await _guard.Received(1).RefusalAsync("contentzoneitems", Arg.Is<Guid?>(g => g == null), Arg.Is<object?>(o => o == null), Arg.Any<ContentZoneItemDTO>(), Arg.Any<CancellationToken>());
        await _service.DidNotReceiveWithAnyArgs().AddItemAsync(default, default!, default);
    }

    [Test]
    public async Task Restore_ComparesTheCurrentDraftWithTheVersion_AndStopsOnARefusal()
    {
        var nodeId = Guid.NewGuid();
        var current = Item(nodeId, "{\"Heading\":\"now\"}");
        var historical = Item(nodeId, "{\"Heading\":\"then\"}");
        _itemStore.GetCurrentDraftAsync(nodeId, Arg.Any<CancellationToken>()).Returns(current);
        _itemStore.GetVersionAsync(historical.Version.Id, Arg.Any<CancellationToken>()).Returns(historical);

        var result = await new ContentZoneItemModel(_model, _services).RestoreVersionAsync(historical.Version.Id, 2);

        Assert.That(result.ErrorMessage, Is.EqualTo(Refused));
        await _guard.Received(1).RefusalAsync("contentzoneitems", nodeId, current, historical, Arg.Any<CancellationToken>());
        await _service.DidNotReceiveWithAnyArgs().RestoreItemVersionAsync(default, default, default, default);
    }
}
