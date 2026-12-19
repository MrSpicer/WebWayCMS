using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Attributes;
using WebWayCMS.ContentZones;
using WebWayCMS.Controllers.Admin.Handlers;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.ContentTypes;
using WebWayCMS.Forms;
using WebWayCMS.Models.ContentZone;
using WebWayCMS.Services.ContentWriting;
using WebWayCMS.Services;
using WebWayCMS.Services.Relations;
using WebWayCMS.Models.Shared;

namespace WebWayCMS.Core.Tests.Inheritance;

/// <summary>The inherit-binding steps of the zone item handler's writes and the zone model's render-time attach.</summary>
[TestFixture]
public class ContentZoneInheritWriteTests
{
    private IContentZoneService _service = null!;
    private IContentStore<ContentZoneDTO> _zoneStore = null!;
    private IContentStore<ContentZoneItemDTO> _itemStore = null!;
    private IWidgetRegistry _registry = null!;
    private IRelationBinder _binder = null!;
    private ContentZoneModel _model = null!;
    private ContentZoneReader _reader = null!;
    private IServiceProvider _services = null!;

    private const string Bound = "{\"TopicId\":\"" + "00000000-0000-0000-0000-000000000001" + "\",\"TopicId@inherit\":{\"type\":\"faqs\",\"relation\":\"FaqTopicId\"}}";

    [SetUp]
    public void SetUp()
    {
        _service = Substitute.For<IContentZoneService>();
        _zoneStore = Substitute.For<IContentStore<ContentZoneDTO>>();
        _itemStore = Substitute.For<IContentStore<ContentZoneItemDTO>>();
        _registry = InheritanceTestSupport.Widgets();
        _registry.ValidateConfiguration(Arg.Any<string>(), Arg.Any<object>(), Arg.Any<WidgetDisplayMode?>()).Returns(new List<string>());
        _registry.ValidateConfiguration(Arg.Any<string>(), Arg.Any<object>(), Arg.Any<WidgetDisplayMode?>(), Arg.Any<IReadOnlyCollection<string>>()).Returns(new List<string>());
        _binder = Substitute.For<IRelationBinder>();
        _binder.ValidateAsync(Arg.Any<object>(), Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns((AdminSaveResult?)null);
        _binder.ValidateAsync(Arg.Any<object>(), Arg.Any<string>(), Arg.Any<IReadOnlyCollection<string>>(), Arg.Any<CancellationToken>()).Returns((AdminSaveResult?)null);
        var history = Substitute.For<IPageHistoryService>();
        _model = new ContentZoneModel(_service, _zoneStore, _itemStore, _registry, Substitute.For<IRouteRegistrationService>(), history, Substitute.For<IWidgetSlotDiscovery>(), new ContentWriteServices(Substitute.For<IChangeSetScope>(), _binder, TestSupport.PassThroughDeletes()));
        _reader = new ContentZoneReader(_service, _registry);

        // Built before stubbing: configuring substitutes inside another substitute's Returns(...) throws.
        var contentTypes = InheritanceTestSupport.ContentTypes();
        var relations = InheritanceTestSupport.Relations();
        _services = Substitute.For<IServiceProvider>();
        _services.GetService(typeof(IContentTypeRegistry)).Returns(contentTypes);
        _services.GetService(typeof(ContentRelationRegistry)).Returns(relations);

        _service.GetOwnedSlotsWithItemsAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(new List<string>());
        _service.GetParentPageNodeForZoneAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(Guid.NewGuid());
    }

    private static ContentZoneItemDTO Item(Guid nodeId, string json = "{}")
        => new ContentZoneItemDTO
        {
            ComponentName = "Topic",
            ComponentPropertiesJson = json,
            IsActive = true,
            Version = new ContentVersion { Node = new ContentNode { Id = nodeId } }
        }.In(Guid.NewGuid());

    private Task<AdminSaveResult> CreateAsync(string json, bool withServices = true)
    {
        var zone = Guid.NewGuid();
        _zoneStore.GetCurrentDraftAsync(zone, Arg.Any<CancellationToken>())
            .Returns(new ContentZoneDTO { Version = new ContentVersion { Node = new ContentNode { Id = zone } } });
        _service.AddItemAsync(zone, Arg.Any<ContentZoneItemDTO>(), Arg.Any<CancellationToken>())
            .Returns(c => c.Arg<ContentZoneItemDTO>() with { Version = new ContentVersion { Node = new ContentNode { Id = Guid.NewGuid() } } });
        var vm = new ContentZoneItemUpsertViewModel { ComponentName = "Topic", ComponentPropertiesJson = json, IsActive = true };
        RelationProperties.Write(vm, [new RelationValue(nameof(ContentZoneItemUpsertViewModel.ContentZoneNodeId), zone, 0, string.Empty)]);
        return new ContentZoneItemModel(_model, withServices ? _services : null).SaveUpsertAsync(vm);
    }

    [Test]
    public async Task Create_BadBinding_IsAConfigurationFieldError_NothingAdded()
    {
        var result = await CreateAsync("{\"Heading@inherit\":{\"type\":\"faqs\"}}", withServices: false);

        Assert.Multiple(() =>
        {
            Assert.That(result.Success, Is.False);
            Assert.That(result.ErrorField, Is.EqualTo(nameof(ContentZoneItemUpsertViewModel.ComponentPropertiesJson)));
            Assert.That(result.ErrorMessage, Does.Contain("Heading"));
        });
        await _service.DidNotReceive().AddItemAsync(Arg.Any<Guid>(), Arg.Any<ContentZoneItemDTO>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Create_UnknownTypeWithRegistries_IsRefused()
    {
        var result = await CreateAsync("{\"TopicId@inherit\":{\"type\":\"widgets\",\"relation\":\"X\"}}");

        Assert.That(result.ErrorMessage, Does.Contain("not a registered content type"));
    }

    [Test]
    public async Task Create_ValidBinding_StoresIt_DropsTheId_ExemptsRequired()
    {
        var result = await CreateAsync(Bound);

        Assert.That(result.Success, Is.True);
        await _service.Received().AddItemAsync(Arg.Any<Guid>(),
            Arg.Is<ContentZoneItemDTO>(i => i.ComponentPropertiesJson.Contains("TopicId@inherit") && !i.ComponentPropertiesJson.Contains("\"TopicId\":")),
            Arg.Any<CancellationToken>());
        _registry.Received().ValidateConfiguration("Topic", Arg.Any<object>(), Arg.Any<WidgetDisplayMode?>(),
            Arg.Is<IReadOnlyCollection<string>>(e => e.Contains("TopicId")));
        await _binder.Received().ValidateAsync(Arg.Any<object>(), Arg.Any<string>(),
            Arg.Is<IReadOnlyCollection<string>>(e => e.Contains("TopicId")), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Create_NoBinding_UsesTheUnexemptedChecks()
    {
        var result = await CreateAsync("{\"Heading\":\"h\"}");

        Assert.That(result.Success, Is.True);
        _registry.Received().ValidateConfiguration("Topic", Arg.Any<object>(), Arg.Any<WidgetDisplayMode?>());
        await _binder.Received().ValidateAsync(Arg.Any<object>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Update_BadBinding_IsRefused_ValidBinding_IsSaved()
    {
        var nodeId = Guid.NewGuid();
        _itemStore.GetCurrentDraftAsync(nodeId, Arg.Any<CancellationToken>()).Returns(Item(nodeId));
        _service.UpdateItemAsync(Arg.Any<ContentZoneItemDTO>(), Arg.Any<CancellationToken>(), Arg.Any<int?>()).Returns(true);
        var handler = new ContentZoneItemModel(_model, _services);

        var refused = await handler.SaveUpsertAsync(new ContentZoneItemUpsertViewModel
        {
            NodeId = nodeId, ComponentName = "Topic", IsActive = true,
            ComponentPropertiesJson = "{\"TopicId@inherit\":{\"type\":\"faqs\"}}"
        });
        var saved = await handler.SaveUpsertAsync(new ContentZoneItemUpsertViewModel
        {
            NodeId = nodeId, ComponentName = "Topic", IsActive = true, ComponentPropertiesJson = Bound
        });

        Assert.Multiple(() =>
        {
            Assert.That(refused.Success, Is.False);
            Assert.That(refused.ErrorField, Is.EqualTo(nameof(ContentZoneItemUpsertViewModel.ComponentPropertiesJson)));
            Assert.That(saved.Success, Is.True);
        });
        await _service.Received(1).UpdateItemAsync(
            Arg.Is<ContentZoneItemDTO>(i => i.ComponentPropertiesJson.Contains("TopicId@inherit")), Arg.Any<CancellationToken>(), Arg.Any<int?>());
    }

    [Test]
    public async Task GetViewModelById_AttachesTheStoredBindings()
    {
        var zone = new ContentZoneDTO { Version = new ContentVersion { Node = new ContentNode { Id = Guid.NewGuid() } } };
        _service.GetZoneByNodeAsync(zone.Version.Node.Id, Arg.Any<CancellationToken>()).Returns(zone);
        _service.GetItemsAsync(zone.Version.Node.Id, Arg.Any<CancellationToken>()).Returns(new List<ContentZoneItemDTO>
        {
            Item(Guid.NewGuid(), "{\"Heading\":\"h\",\"TopicId@inherit\":{\"type\":\"faqs\",\"relation\":\"FaqTopicId\"}}")
        });

        var vm = await _reader.GetViewModelByIdAsync(zone.Version.Node.Id);

        var config = (InheritTopicWidgetConfig)vm!.ZoneObjects.Single().ComponentProperties;
        Assert.Multiple(() =>
        {
            Assert.That(config.Heading, Is.EqualTo("h"));
            Assert.That(config.InheritBindings["topicid"], Is.EqualTo(new InheritBinding("faqs", "FaqTopicId")));
        });
    }

    [Test]
    public void ReadInheritBindings_MapsJsonNamesToProperties_IgnoresOthers()
    {
        var bindings = ContentZoneModel.ReadInheritBindings(typeof(InheritTopicWidgetConfig),
            "{\"faq@inherit\":{\"type\":\"faqs\"},\"Heading@inherit\":{\"type\":\"faqs\"},\"FaqId@inherit\":{\"type\":\"x\"}}");

        Assert.Multiple(() =>
        {
            Assert.That(bindings.Keys, Is.EqualTo(new[] { "FaqId" }));
            Assert.That(bindings["FaqId"], Is.EqualTo(new InheritBinding("faqs", null)));
            Assert.That(ContentZoneModel.ReadInheritBindings(typeof(InheritTopicWidgetConfig), "{}"), Is.Empty);
        });
    }
}
