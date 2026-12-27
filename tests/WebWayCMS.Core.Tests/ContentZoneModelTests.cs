using System.Reflection;

using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.ViewFeatures;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Attributes;
using WebWayCMS.ContentZones;
using WebWayCMS.Controllers.Admin.Handlers;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Hooks;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.Lifecycle;
using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Data.Services.Variants;
using WebWayCMS.Forms;
using WebWayCMS.Models.ContentZone;
using WebWayCMS.Services.ContentOperations;
using WebWayCMS.Services.ContentWriting;
using WebWayCMS.Services;
using WebWayCMS.Models.Shared;

namespace WebWayCMS.Core.Tests;

[TestFixture]
public class ContentZoneModelTests
{
    private IContentZoneService _service = null!;
    private IContentStore<ContentZoneDTO> _zoneStore = null!;
    private IContentStore<ContentZoneItemDTO> _itemStore = null!;
    private IWidgetRegistry _registry = null!;
    private IViewDiscoveryService _viewDiscovery = null!;
    private ICMSRouteService _routeService = null!;
    private IRouteRegistrationService _routeRegistration = null!;
    private IChangeSetScope _changeSetScope = null!;
    private IContentVersionDeletionHook _deletionHook = null!;
    private IWidgetSlotDiscovery _slotDiscovery = null!;
    private ContentZoneModel _model = null!;
    private ContentZoneReader _reader = null!;
    private ContentZoneAdminHandler _admin = null!;

    /// <summary>The zone item handler over this fixture's model (the old zone child handler's home).</summary>
    private ContentZoneItemModel Items => new(_model);

    /// <summary>The zone item admin screens over <see cref="Items"/>.</summary>
    private ContentZoneItemAdminHandler ItemsAdmin => new(Items, _itemStore, _model);

    private static readonly Microsoft.AspNetCore.Http.IQueryCollection NoQuery = new Microsoft.AspNetCore.Http.QueryCollection();

    /// <summary>Creates an item in <paramref name="zoneId"/> (stubbed as an existing zone) through the item handler.</summary>
    private Task<AdminSaveResult> CreateInZoneAsync(Guid zoneId, ContentZoneItemUpsertViewModel vm)
    {
        _zoneStore.GetCurrentDraftAsync(zoneId, Arg.Any<CancellationToken>())
            .Returns(new ContentZoneDTO { Version = new ContentVersion { Node = new ContentNode { Id = zoneId } } });
        RelationProperties.Write(vm, [new RelationValue(nameof(ContentZoneItemUpsertViewModel.ContentZoneNodeId), zoneId, 0, string.Empty)]);
        return Items.SaveUpsertAsync(vm);
    }

    [SetUp]
    public void SetUp()
    {
        _service = Substitute.For<IContentZoneService>();
        _zoneStore = Substitute.For<IContentStore<ContentZoneDTO>>();
        _itemStore = Substitute.For<IContentStore<ContentZoneItemDTO>>();
        _routeService = Substitute.For<ICMSRouteService>();
        _routeRegistration = Substitute.For<IRouteRegistrationService>();
        _registry = RegistrySubstitutes.Widgets();
        _viewDiscovery = Substitute.For<IViewDiscoveryService>();
        _changeSetScope = Substitute.For<IChangeSetScope>();
        _slotDiscovery = Substitute.For<IWidgetSlotDiscovery>();
        _deletionHook = Substitute.For<IContentVersionDeletionHook>();
        _deletionHook.RefuseAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns((string?)null);
        _model = new ContentZoneModel(_service, _zoneStore, _itemStore, _registry, _routeRegistration, _slotDiscovery, new ContentWriteServices(_changeSetScope, TestSupport.AcceptingBinder(), TestSupport.PassThroughDeletes(), hooks: new ContentStoreHooks([], [_deletionHook])));
        _reader = new ContentZoneReader(_service, _registry);
        _admin = new ContentZoneAdminHandler(_model, _zoneStore, _service, _registry, _viewDiscovery, _routeService);

        _service.GetItemsAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(new List<ContentZoneItemDTO>());
        _service.GetOwnedSlotsWithItemsAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(new List<string>());
        _service.GetDescendantItemNodeIdsAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(new List<Guid>());
    }

    private static ContentZoneDTO Zone(Guid? nodeId = null, string name = "Zone")
    {
        var nid = nodeId ?? Guid.NewGuid();
        return new ContentZoneDTO
        {
            VersionId = Guid.NewGuid(),
            Name = name,
            Version = new ContentVersion
            {
                NodeId = nid,
                Node = new ContentNode { Id = nid, CreatedUtc = DateTime.UtcNow },
                Title = name,
                Slug = "z",
                VersionNumber = 0,
                State = ContentVersionState.Draft
            }
        };
    }

    private static ContentZoneItemDTO Item(string component, string json, int ordinal = 0)
    {
        return new ContentZoneItemDTO
        {
            VersionId = Guid.NewGuid(),
            ComponentName = component,
            ComponentPropertiesJson = json,
            IsActive = true,
            Version = new ContentVersion
            {
                Node = new ContentNode { Id = Guid.NewGuid(), CreatedUtc = DateTime.UtcNow },
                Title = component,
                VersionNumber = 0,
                State = ContentVersionState.Draft
            }
        }.In(Guid.NewGuid(), ordinal);
    }

    private static ViewDataDictionary NewViewData() => new(new EmptyModelMetadataProvider(), new ModelStateDictionary());

    [Test]
    public void Constructor_NullArguments_Throw()
    {
        Assert.Multiple(() =>
        {
            Assert.That(() => new ContentZoneModel(null!, _zoneStore, _itemStore, _registry, _routeRegistration, _slotDiscovery, new ContentWriteServices(_changeSetScope, TestSupport.AcceptingBinder(), TestSupport.PassThroughDeletes())), Throws.ArgumentNullException);
            Assert.That(() => new ContentZoneModel(_service, null!, _itemStore, _registry, _routeRegistration, _slotDiscovery, new ContentWriteServices(_changeSetScope, TestSupport.AcceptingBinder(), TestSupport.PassThroughDeletes())), Throws.ArgumentNullException);
            Assert.That(() => new ContentZoneModel(_service, _zoneStore, null!, _registry, _routeRegistration, _slotDiscovery, new ContentWriteServices(_changeSetScope, TestSupport.AcceptingBinder(), TestSupport.PassThroughDeletes())), Throws.ArgumentNullException);
            Assert.That(() => new ContentZoneModel(_service, _zoneStore, _itemStore, null!, _routeRegistration, _slotDiscovery, new ContentWriteServices(_changeSetScope, TestSupport.AcceptingBinder(), TestSupport.PassThroughDeletes())), Throws.ArgumentNullException);
            Assert.That(() => new ContentZoneAdminHandler(_model, _zoneStore, _service, _registry, null!, _routeService), Throws.ArgumentNullException);
            Assert.That(() => new ContentZoneAdminHandler(_model, _zoneStore, _service, _registry, _viewDiscovery, null!), Throws.ArgumentNullException);
            Assert.That(() => new ContentZoneModel(_service, _zoneStore, _itemStore, _registry, null!, _slotDiscovery, new ContentWriteServices(_changeSetScope, TestSupport.AcceptingBinder(), TestSupport.PassThroughDeletes())), Throws.ArgumentNullException);
            Assert.That(() => new ContentZoneModel(_service, _zoneStore, _itemStore, _registry, _routeRegistration, _slotDiscovery, new ContentWriteServices(null!, TestSupport.AcceptingBinder(), TestSupport.PassThroughDeletes())), Throws.ArgumentNullException);
        });
    }

    [Test]
    public async Task DeleteItemVariantAsync_ReportsTheStoresResult()
    {
        var nodeId = Guid.NewGuid();
        var variant = new Data.Services.Variants.ContentVariant("fr", string.Empty);
        _itemStore.DeleteVariantAsync(nodeId, variant, Arg.Any<CancellationToken>())
            .Returns(new ContentWriteResult(true));

        var result = await _model.DeleteItemVariantAsync(nodeId, variant);

        Assert.That(result.Success, Is.True);
    }

    [Test]
    public void Metadata()
    {
        Assert.Multiple(() =>
        {
            Assert.That(_model.ContentType, Is.EqualTo("contentzones"));
            Assert.That(_model.DisplayName, Is.EqualTo("Content Zone"));
            Assert.That(_admin.IndexViewPath, Does.Contain("ContentZones.cshtml"));
            Assert.That(_admin.UpsertViewPath, Does.Contain("ContentZoneUpsert.cshtml"));
            Assert.That(_admin.HasSecondaryApiList, Is.False);
            Assert.That(_admin.RegistryHandler, Is.Not.Null);
            Assert.That(_admin.IsCultureNeutral, Is.True);
        });
    }

    [Test]
    public async Task DeserializeProperties_AllBranches()
    {
        var zoneId = Guid.NewGuid();
        var zone = Zone(zoneId, "Z");
        var items = new List<ContentZoneItemDTO>
        {
            Item("WithDefault", "{}", 1),
            Item("NoDefault", "", 2),
            Item("Typed", "{\"x\":5}", 3),
            Item("Untyped", "{\"a\":1}", 4),
            Item("Bad", "{bad", 5),
            Item("TypedNull", "null", 6)
        };
        _service.GetZoneByNodeAsync(zoneId, Arg.Any<CancellationToken>()).Returns(zone);
        _service.GetItemsAsync(zoneId, Arg.Any<CancellationToken>()).Returns(items);

        _registry.CreateDefaultConfiguration("WithDefault").Returns(new SampleZoneConfig());
        _registry.CreateDefaultConfiguration("NoDefault").Returns((object?)null);
        _registry.GetByName("Typed").Returns(new WidgetRegistrationInfo { Name = "Typed", ConfigurationTypeName = typeof(SampleZoneConfig).FullName });
        _registry.GetByName("Untyped").Returns((WidgetRegistrationInfo?)null);
        _registry.GetByName("Bad").Returns((WidgetRegistrationInfo?)null);
        _registry.GetByName("TypedNull").Returns(new WidgetRegistrationInfo { Name = "TypedNull", ConfigurationTypeName = typeof(SampleZoneConfig).FullName });

        var vm = await _reader.GetViewModelByIdAsync(zoneId);

        Assert.That(vm!.ZoneObjects, Has.Count.EqualTo(6));
    }

    [Test]
    public async Task MapToViewModel_MetadataDeserialized_AndAttachedToWidgetConfig()
    {
        var zoneId = Guid.NewGuid();
        var zone = Zone(zoneId, "Z");

        var metadataItem = Item("Widget", "{}", 1);
        metadataItem.MetadataJson = "{\"displayMode\":\"List\",\"adminLabel\":\"Admin Label\",\"cssClass\":\"c\",\"anchorId\":\"a\"}";

        var malformedItem = Item("Widget", "{}", 2);
        malformedItem.MetadataJson = "{bad";

        var nullItem = Item("Widget", "{}", 3);
        nullItem.MetadataJson = "null";

        var emptyItem = Item("Widget", "{}", 4);
        emptyItem.MetadataJson = "{}";

        _service.GetZoneByNodeAsync(zoneId, Arg.Any<CancellationToken>()).Returns(zone);
        _service.GetItemsAsync(zoneId, Arg.Any<CancellationToken>()).Returns(new List<ContentZoneItemDTO> { metadataItem, malformedItem, nullItem, emptyItem });
        // Fresh instance per item (matching the production registry's Activator semantics), so the
        // per-item metadata attachment doesn't leak across items.
        _registry.CreateDefaultConfiguration("Widget").Returns(_ => new SampleWidgetConfig());
        _registry.GetByName("Widget").Returns(new WidgetRegistrationInfo { Name = "Widget", SupportsList = true });

        var vm = await _reader.GetViewModelByIdAsync(zoneId);

        Assert.Multiple(() =>
        {
            var objs = vm!.ZoneObjects!;
            Assert.That(objs, Has.Count.EqualTo(4));

            // Valid metadata deserializes and is attached to the WidgetConfiguration.
            var good = objs.First(o => o.Ordinal == 1);
            Assert.That(good.Metadata.DisplayMode, Is.EqualTo(WidgetDisplayMode.List));
            Assert.That(good.Metadata.AdminLabel, Is.EqualTo("Admin Label"));
            Assert.That(good.Metadata.CssClass, Is.EqualTo("c"));
            Assert.That(good.Metadata.AnchorId, Is.EqualTo("a"));
            var goodConfig = good.ComponentProperties as SampleWidgetConfig;
            Assert.That(goodConfig, Is.Not.Null);
            Assert.That(goodConfig!.Metadata.DisplayMode, Is.EqualTo(WidgetDisplayMode.List), "metadata must be attached to the config");
            Assert.That(goodConfig.ZoneItemNodeId, Is.EqualTo(good.Id), "the item id must be attached to the config");

            // Malformed / null / "{}" all degrade to an empty metadata document.
            Assert.That(objs.First(o => o.Ordinal == 2).Metadata.DisplayMode, Is.EqualTo(WidgetDisplayMode.Single));
            Assert.That(objs.First(o => o.Ordinal == 3).Metadata.DisplayMode, Is.EqualTo(WidgetDisplayMode.Single));
            Assert.That(objs.First(o => o.Ordinal == 4).Metadata.AdminLabel, Is.Null);
        });
    }

    [TestCase(false)]
    [TestCase(null)]
    public async Task MapToViewModel_StoredListMode_WidgetWithoutListSupport_RendersSingle(bool? supportsList)
    {
        var zoneId = Guid.NewGuid();
        var item = Item("Widget", "{}", 1);
        item.MetadataJson = "{\"DisplayMode\":\"List\"}";

        _service.GetZoneByNodeAsync(zoneId, Arg.Any<CancellationToken>()).Returns(Zone(zoneId, "Z"));
        _service.GetItemsAsync(zoneId, Arg.Any<CancellationToken>()).Returns(new List<ContentZoneItemDTO> { item });
        _registry.CreateDefaultConfiguration("Widget").Returns(_ => new SampleWidgetConfig());
        _registry.GetByName("Widget").Returns(supportsList == null
            ? null
            : new WidgetRegistrationInfo { Name = "Widget", SupportsList = supportsList.Value });

        var vm = await _reader.GetViewModelByIdAsync(zoneId);

        var obj = vm!.ZoneObjects!.Single();
        Assert.Multiple(() =>
        {
            Assert.That(obj.Metadata.DisplayMode, Is.EqualTo(WidgetDisplayMode.Single));
            Assert.That(((SampleWidgetConfig)obj.ComponentProperties).Metadata.DisplayMode, Is.EqualTo(WidgetDisplayMode.Single));
        });
    }

    [Test]
    public async Task GetViewModelByIdAsync_NotFound_ReturnsNull()
    {
        _service.GetZoneByNodeAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns((ContentZoneDTO?)null);
        Assert.That(await _reader.GetViewModelByIdAsync(Guid.NewGuid()), Is.Null);
    }

    [Test]
    public async Task GetOrCreateAndSlotViewModels()
    {
        var zone = Zone();
        _service.GetOrCreateByPageSlotAsync(Arg.Any<Guid>(), "S", Arg.Any<CancellationToken>()).Returns((zone, new OwnedZone()));
        _service.GetOrCreateByItemSlotAsync(Arg.Any<Guid>(), "S", Arg.Any<CancellationToken>()).Returns((zone, new OwnedZone()));

        Assert.Multiple(async () =>
        {
            Assert.That(await _reader.GetOrCreateViewModelByPageSlotAsync(Guid.NewGuid(), "S"), Is.Not.Null);
            Assert.That(await _reader.GetOrCreateViewModelByItemSlotAsync(Guid.NewGuid(), "S"), Is.Not.Null);
        });
    }

    [Test]
    public async Task MapToViewModel_EmptyNodeId_ReturnsEmptyViewModel()
    {
        var zone = new ContentZoneDTO { Version = new ContentVersion { Node = new ContentNode { Id = Guid.Empty } } };
        _service.GetOrCreateByPageSlotAsync(Arg.Any<Guid>(), "Empty", Arg.Any<CancellationToken>()).Returns((zone, new OwnedZone()));

        var vm = await _reader.GetOrCreateViewModelByPageSlotAsync(Guid.NewGuid(), "Empty");

        Assert.Multiple(() =>
        {
            Assert.That(vm.Id, Is.EqualTo(Guid.Empty));
            Assert.That(vm.ZoneObjects, Is.Empty);
        });
        await _service.DidNotReceive().GetItemsAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task GetViewModelByPageSlot_NullAssignment_NullZone_AndFound()
    {
        var pageNodeId = Guid.NewGuid();
        _service.GetByPageSlotAsync(pageNodeId, "none", Arg.Any<CancellationToken>()).Returns((OwnedZone?)null);
        Assert.That(await _reader.GetViewModelByPageSlotAsync(pageNodeId, "none"), Is.Null);

        var assignment = new OwnedZone { ZoneNodeId = Guid.NewGuid() };
        _service.GetByPageSlotAsync(pageNodeId, "slot", Arg.Any<CancellationToken>()).Returns(assignment);
        _service.GetZoneByNodeAsync(assignment.ZoneNodeId, Arg.Any<CancellationToken>()).Returns((ContentZoneDTO?)null, Zone());
        Assert.That(await _reader.GetViewModelByPageSlotAsync(pageNodeId, "slot"), Is.Null);
        Assert.That(await _reader.GetViewModelByPageSlotAsync(pageNodeId, "slot"), Is.Not.Null);
    }

    [Test]
    public async Task GetViewModelByItemSlot_NullAssignment_AndFound()
    {
        var parent = Guid.NewGuid();
        _service.GetByItemSlotAsync(parent, "none", Arg.Any<CancellationToken>()).Returns((OwnedZone?)null);
        Assert.That(await _reader.GetViewModelByItemSlotAsync(parent, "none"), Is.Null);

        var assignment = new OwnedZone { ZoneNodeId = Guid.NewGuid() };
        _service.GetByItemSlotAsync(parent, "slot", Arg.Any<CancellationToken>()).Returns(assignment);
        _service.GetZoneByNodeAsync(assignment.ZoneNodeId, Arg.Any<CancellationToken>()).Returns(Zone());
        Assert.That(await _reader.GetViewModelByItemSlotAsync(parent, "slot"), Is.Not.Null);
    }

    [Test]
    public async Task PassthroughCrudAndItemOperations()
    {
        var zone = Zone();
        var item = Item("C", "{}");
        _zoneStore.GetCurrentDraftAsync(zone.Version.Node.Id, Arg.Any<CancellationToken>()).Returns(zone);
        _service.AddItemAsync(zone.Version.Node.Id, Arg.Any<ContentZoneItemDTO>(), Arg.Any<CancellationToken>()).Returns(item);
        _service.UpdateItemAsync(Arg.Any<ContentZoneItemDTO>(), Arg.Any<CancellationToken>()).Returns(true);
        _service.RemoveItemAsync(item.Version.Node.Id, Arg.Any<CancellationToken>()).Returns(true);
        _itemStore.GetCurrentDraftAsync(item.Version.Node.Id, Arg.Any<CancellationToken>()).Returns(item);
        _itemStore.GetVersionAsync(item.VersionId, Arg.Any<CancellationToken>()).Returns(item);
        _itemStore.DeleteVersionAsync(item.VersionId, Arg.Any<CancellationToken>()).Returns(true);
        _service.ReorderItemsAsync(zone.Version.Node.Id, Arg.Any<List<Guid>>(), Arg.Any<CancellationToken>()).Returns(true);
        _itemStore.GetAllVersionsAsync(item.Version.Node.Id, Arg.Any<CancellationToken>()).Returns(new List<ContentZoneItemDTO> { item });
        _service.GetItemsAsync(zone.Version.Node.Id, Arg.Any<CancellationToken>()).Returns(new List<ContentZoneItemDTO> { item });

        Assert.Multiple(async () =>
        {
            Assert.That(await _model.GetByIdAsync(zone.Version.Node.Id), Is.SameAs(zone));
            Assert.That(await _model.AddItemAsync(zone.Version.Node.Id, item), Is.SameAs(item));
            Assert.That(await _model.UpdateItemAsync(item), Is.True);
            Assert.That(await _model.RemoveItemAsync(item.Version.Node.Id), Is.True);
            Assert.That(await _model.GetItemByNodeIdAsync(item.Version.Node.Id), Is.SameAs(item));
            Assert.That(await _model.GetItemVersionAsync(item.VersionId), Is.SameAs(item));
            Assert.That(await _model.DeleteItemVersionAsync(item.VersionId), Is.True);
            Assert.That(await _model.ReorderItemsAsync(zone.Version.Node.Id, new List<Guid>()), Is.True);
            Assert.That(await _model.GetAllItemVersionsAsync(item.Version.Node.Id), Has.Count.EqualTo(1));
            Assert.That(await _model.GetItemsAsync(zone.Version.Node.Id), Has.Count.EqualTo(1));
            Assert.That(await _model.DeleteAsync(zone.Version.Node.Id), Is.True);
        });
    }

    [Test]
    public async Task GetByIdAndGetZones_InANonDefaultVariant_ReadTheDefaultVariantZones()
    {
        var scope = new ContentVariantScope();
        var model = new ContentZoneModel(_service, _zoneStore, _itemStore, _registry, _routeRegistration, _slotDiscovery, new ContentWriteServices(_changeSetScope, TestSupport.AcceptingBinder(), TestSupport.PassThroughDeletes(), variantScope: scope));
        var zone = Zone();
        var seen = new List<ContentVariant>();
        _zoneStore.GetCurrentDraftAsync(zone.Version.Node.Id, Arg.Any<CancellationToken>())
            .Returns(ci =>
            {
                seen.Add(scope.Current);
                return scope.Current == ContentVariant.Default ? zone : null;
            });
        _zoneStore.FindCurrentDraftsAsync(Arg.Any<System.Linq.Expressions.Expression<Func<ContentZoneDTO, bool>>>(), Arg.Any<CancellationToken>())
            .Returns(ci =>
            {
                seen.Add(scope.Current);
                return scope.Current == ContentVariant.Default ? new List<ContentZoneDTO> { zone } : [];
            });

        ContentZoneDTO? found;
        List<ContentZoneDTO> zones;
        List<ContentZoneDTO> none;
        using (scope.Use(new ContentVariant("fr", string.Empty)))
        {
            found = await model.GetByIdAsync(zone.Version.Node.Id);
            zones = await model.GetZonesAsync([zone.Version.Node.Id]);
            none = await model.GetZonesAsync([]);
        }

        Assert.Multiple(() =>
        {
            Assert.That(found, Is.SameAs(zone));
            Assert.That(zones.Single(), Is.SameAs(zone));
            Assert.That(none, Is.Empty);
            Assert.That(seen, Is.All.EqualTo(ContentVariant.Default));
        });
    }

    [Test]
    public async Task GetIndexViewModelAsync_Parameterless()
    {
        _zoneStore.StubCurrentDrafts(Zone());
        _service.GetZoneNodeIdsWithChildrenAsync(Arg.Any<IEnumerable<Guid>>(), Arg.Any<CancellationToken>()).Returns(new HashSet<Guid>());
        _service.GetAssignmentCountsByNodeIdAsync(Arg.Any<IEnumerable<Guid>>(), Arg.Any<CancellationToken>()).Returns(new Dictionary<Guid, int>());

        Assert.That(await _admin.GetIndexViewModelAsync(), Is.InstanceOf<ContentZoneIndexViewModel>());
    }

    [Test]
    public async Task GetIndexViewModelAsync_Query_PageZoneAndDefault()
    {
        _service.GetZoneNodeIdsWithChildrenAsync(Arg.Any<IEnumerable<Guid>>(), Arg.Any<CancellationToken>()).Returns(new HashSet<Guid>());
        _service.GetAssignmentCountsByNodeIdAsync(Arg.Any<IEnumerable<Guid>>(), Arg.Any<CancellationToken>()).Returns(new Dictionary<Guid, int>());
        _zoneStore.StubCurrentDrafts();
        var pageId = Guid.NewGuid();
        var zoneId = Guid.NewGuid();
        _service.GetAllByPageAsync(pageId, Arg.Any<CancellationToken>()).Returns(new List<ContentZoneDTO>());
        _routeService.GetByOwningContentAsync(pageId, Arg.Any<CancellationToken>()).Returns(new List<CMSRouteDTO> { new() { Pattern = "/r" } });
        _service.GetAllByParentZoneAsync(zoneId, Arg.Any<CancellationToken>()).Returns(new List<ContentZoneDTO>());
        _service.GetZoneByNodeAsync(zoneId, Arg.Any<CancellationToken>()).Returns(new ContentZoneDTO { Name = "Parent" });

        var handler = (IAdminCrudHandler)_admin;
        var pageQuery = new QueryCollection(new Dictionary<string, Microsoft.Extensions.Primitives.StringValues> { ["pageId"] = pageId.ToString() });
        var zoneQuery = new QueryCollection(new Dictionary<string, Microsoft.Extensions.Primitives.StringValues> { ["zoneId"] = zoneId.ToString() });
        var emptyQuery = new QueryCollection();

        Assert.Multiple(async () =>
        {
            Assert.That(((ContentZoneIndexViewModel)await handler.GetIndexViewModelAsync(pageQuery, default)).FilterPageRoute, Is.EqualTo("/r"));
            Assert.That(((ContentZoneIndexViewModel)await handler.GetIndexViewModelAsync(zoneQuery, default)).FilterParentZoneName, Is.EqualTo("Parent"));
            Assert.That(await handler.GetIndexViewModelAsync(emptyQuery, default), Is.InstanceOf<ContentZoneIndexViewModel>());
        });
    }

    [Test]
    public async Task GetUpsertViewModelAsync_NullFoundAndMissing()
    {
        var zone = Zone();
        _zoneStore.GetCurrentDraftAsync(zone.Version.Node.Id, Arg.Any<CancellationToken>()).Returns(zone);
        _zoneStore.GetCurrentDraftAsync(Arg.Is<Guid>(g => g != zone.Version.Node.Id), Arg.Any<CancellationToken>()).Returns((ContentZoneDTO?)null);
        var q = new QueryCollection();

        Assert.Multiple(async () =>
        {
            Assert.That(await _model.GetUpsertViewModelAsync(null, q), Is.InstanceOf<ContentZoneUpsertViewModel>());
            Assert.That(await _model.GetUpsertViewModelAsync(zone.Version.Node.Id, q), Is.Not.Null);
            Assert.That(await _model.GetUpsertViewModelAsync(Guid.NewGuid(), q), Is.Null);
        });
    }

    [Test]
    public async Task SaveUpsertAsync_CreateEditUpdateFailAndNotFound()
    {
        var zone = Zone();
        _zoneStore.GetCurrentDraftAsync(zone.Version.Node.Id, Arg.Any<CancellationToken>()).Returns(zone);
        _zoneStore.SaveDraftAsync(Arg.Any<ContentZoneDTO>(), Arg.Any<int?>(), Arg.Any<CancellationToken>())
            .Returns(new ContentWriteResult(true), new ContentWriteResult(false, "err"));

        Assert.Multiple(async () =>
        {
            // A zone is created by what renders it (a page, page layout or container widget), never here.
            var create = await _model.SaveUpsertAsync(new ContentZoneUpsertViewModel { NodeId = null, Name = "N", Title = "T" });
            Assert.That(create.Success, Is.False);
            Assert.That(create.ErrorMessage, Is.EqualTo(ContentZoneModel.CreateRefusedMessage));
            Assert.That((await _model.SaveUpsertAsync(new ContentZoneUpsertViewModel { NodeId = zone.Version.Node.Id, Name = "N", Title = "T" })).Success, Is.True);
            Assert.That((await _model.SaveUpsertAsync(new ContentZoneUpsertViewModel { NodeId = zone.Version.Node.Id, Name = "N", Title = "T" })).Success, Is.False);
        });

        _zoneStore.GetCurrentDraftAsync(Arg.Is<Guid>(g => g != zone.Version.Node.Id), Arg.Any<CancellationToken>()).Returns((ContentZoneDTO?)null);
        Assert.That((await _model.SaveUpsertAsync(new ContentZoneUpsertViewModel { NodeId = Guid.NewGuid(), Name = "N", Title = "T" })).Success, Is.False);
    }

    [Test]
    public async Task ApiListSecondaryAndCreateEmpty()
    {
        _zoneStore.GetAllCurrentDraftsAsync(Arg.Any<CancellationToken>()).Returns(new List<ContentZoneDTO>
        {
            Zone(name: ""),
            new ContentZoneDTO { Name = "n", Version = new ContentVersion { Node = new ContentNode { Id = Guid.NewGuid() }, Title = "HasTitle" } }
        });

        Assert.Multiple(async () =>
        {
            Assert.That(await _admin.GetApiListAsync(), Is.Not.Empty);
            Assert.That(await _admin.GetSecondaryApiListAsync("x"), Is.Empty);
            Assert.That(_model.CreateEmptyUpsertViewModel(), Is.InstanceOf<ContentZoneUpsertViewModel>());
        });
    }

    [Test]
    public async Task VersionHistory_BuildAndDeleteVersion()
    {
        var nodeId = Guid.NewGuid();
        _zoneStore.GetAllVersionsAsync(nodeId, Arg.Any<CancellationToken>()).Returns(new List<ContentZoneDTO> { Zone(nodeId) });
        _zoneStore.DeleteVersionAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(true);

        Assert.Multiple(async () =>
        {
            Assert.That(await _model.GetVersionHistoryViewModelAsync(nodeId), Is.Not.Null);
            Assert.That(await _model.DeleteVersionAsync(Guid.NewGuid()), Is.True);
        });
    }

    [Test]
    public async Task RestoreVersion_HistoricalFoundAndMissing()
    {
        _zoneStore.GetVersionAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns((ContentZoneDTO?)null);
        Assert.That(await _model.GetRestoreVersionViewModelAsync(Guid.NewGuid()), Is.Null);

        var zone = Zone();
        _zoneStore.GetVersionAsync(zone.VersionId, Arg.Any<CancellationToken>()).Returns(zone);
        _zoneStore.GetCurrentDraftAsync(zone.Version.Node.Id, Arg.Any<CancellationToken>()).Returns(zone);
        Assert.That(await _model.GetRestoreVersionViewModelAsync(zone.VersionId), Is.InstanceOf<ContentZoneUpsertViewModel>());
    }

    [Test]
    public async Task PublishAsync_DelegatesToStore()
    {
        _zoneStore.PublishAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(new ContentWriteResult(true));

        Assert.That((await _model.PublishAsync(Guid.NewGuid())).Success, Is.True);
    }

    // --- Child handler ---

    [Test]
    public void ItemModel_Constructor_NullModel_Throws()
        => Assert.That(() => new ContentZoneItemModel(null!), Throws.ArgumentNullException);

    [Test]
    public async Task ItemAdmin_ApiListPage_IsEmpty_LikeItsPickerList()
    {
        var page = await ItemsAdmin.GetApiListPageAsync(0, 10);

        Assert.That((page.Items.Count, page.Total), Is.EqualTo((0, 0)));
    }

    [Test]
    public async Task ItemModel_Metadata()
    {
        IAdminCrudHandler child = ItemsAdmin;
        StubItemIndex([], []);

        Assert.Multiple(async () =>
        {
            Assert.That(child.ContentType, Is.EqualTo("contentzoneitems"));
            Assert.That(child.DisplayName, Is.EqualTo("Content Zone Item"));
            Assert.That(child.SupportsPublishing, Is.False);
            Assert.That(child.DeleteRemovesItem, Is.True);
            Assert.That(child.IndexViewPath, Does.Contain("ContentZoneItems.cshtml"));
            Assert.That(child.UpsertViewPath, Does.Contain("ContentZoneItemUpsert.cshtml"));
            Assert.That(child.SupportsVersionHistory, Is.True);
            Assert.That(child.HasSecondaryApiList, Is.False);
            Assert.That(child.RegistryHandler, Is.Null);
            Assert.That(child.CreateEmptyUpsertViewModel(), Is.InstanceOf<ContentZoneItemUpsertViewModel>());
            Assert.That(await child.GetApiListAsync(), Is.Empty);
            Assert.That(await child.GetSecondaryApiListAsync("x"), Is.Empty);
            Assert.That(await child.GetIndexViewModelAsync(), Is.InstanceOf<ContentZoneItemsIndexViewModel>());
        });
    }

    private static Microsoft.AspNetCore.Http.IQueryCollection ZoneQuery(string value)
        => new Microsoft.AspNetCore.Http.QueryCollection(new Dictionary<string, Microsoft.Extensions.Primitives.StringValues>
        {
            ["contentzonenodeid"] = value
        });

    /// <summary>Stubs the unfiltered index's reads: every item and zone, their owners and the published items.</summary>
    private void StubItemIndex(List<ContentZoneItemDTO> items, List<ContentZoneDTO> zones,
        Dictionary<Guid, ZoneOwnerSummary>? owners = null, HashSet<Guid>? published = null, HashSet<Guid>? pending = null)
    {
        _service.GetItemsWithUnpublishedChangesAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(pending ?? []);
        _itemStore.StubCurrentDrafts(items.ToArray());
        _zoneStore.FindCurrentDraftsAsync(Arg.Any<System.Linq.Expressions.Expression<Func<ContentZoneDTO, bool>>>(), Arg.Any<CancellationToken>())
            .Returns(c => zones.Where(c.Arg<System.Linq.Expressions.Expression<Func<ContentZoneDTO, bool>>>().Compile()).ToList());
        _service.GetZoneOwnerSummariesAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(owners ?? []);
        _itemStore.GetPublishedNodeIdsAsync(Arg.Any<CancellationToken>()).Returns(published ?? []);
    }

    [Test]
    public async Task ItemModel_Index_ListsTheNamedZonesItems()
    {
        var zone = Zone();
        var item = Item("C", "{}");
        _zoneStore.GetCurrentDraftAsync(zone.Version.Node.Id, Arg.Any<CancellationToken>()).Returns(zone);
        _itemStore.FindCurrentDraftsRelatedPageAsync(ZoneRelations.Zone, zone.Version.Node.Id, Arg.Any<int>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(new ContentPage<ContentZoneItemDTO>([item], 1, 0, ContentPaging.DefaultTake));
        StubItemIndex([], []);

        Assert.Multiple(async () =>
        {
            Assert.That(((ContentZoneItemsIndexViewModel)await ItemsAdmin.GetIndexViewModelAsync(NoQuery)).ZoneId, Is.EqualTo(Guid.Empty));
            Assert.That(((ContentZoneItemsIndexViewModel)await ItemsAdmin.GetIndexViewModelAsync(ZoneQuery("not-a-guid"))).ZoneId, Is.EqualTo(Guid.Empty));
            Assert.That(((ContentZoneItemsIndexViewModel)await ItemsAdmin.GetIndexViewModelAsync(ZoneQuery(Guid.NewGuid().ToString()))).ZoneId, Is.EqualTo(Guid.Empty));

            var index = (ContentZoneItemsIndexViewModel)await ItemsAdmin.GetIndexViewModelAsync(ZoneQuery(zone.Version.Node.Id.ToString()));
            Assert.That(index.ZoneId, Is.EqualTo(zone.Version.Node.Id));
            Assert.That(index.ZoneName, Is.EqualTo("Zone"));
            Assert.That(index.Items.Single().Id, Is.EqualTo(item.Version.Node.Id));
        });
    }

    [Test]
    public async Task ItemModel_Index_NoZone_ListsEveryCurrentDraftWithItsLocationAndState()
    {
        var pageZone = Zone(name: "Main");
        var layoutZone = Zone(name: "Footer");
        var nestedZone = Zone(name: "Left");
        var outsideOwnerZone = Zone(name: "Right");
        var goneOwnerZone = Zone(name: "Gone");
        var ownerless = Zone(name: "Old");
        var unknownZone = Guid.NewGuid();

        var pageId = Guid.NewGuid();
        var layoutId = Guid.NewGuid();
        var outsideOwner = Item("Tabs", "{}");
        var goneOwnerId = Guid.NewGuid();

        var container = Item("Layout", "{}", ordinal: 1).In(pageZone.Version.Node.Id, 1);
        var live = Item("RichText", "{}").In(pageZone.Version.Node.Id, 0);
        live.Version.State = ContentVersionState.Published;
        var pending = Item("Image", "{}").In(layoutZone.Version.Node.Id);
        var removed = (Item("Article", "{}") with { IsActive = false }).In(nestedZone.Version.Node.Id);
        var inOutsideOwner = Item("Faq", "{}").In(outsideOwnerZone.Version.Node.Id);
        var inGoneOwner = Item("Gallery", "{}").In(goneOwnerZone.Version.Node.Id);
        var inOwnerless = Item("Legacy", "{}").In(ownerless.Version.Node.Id);
        var inUnknown = Item("Stray", "{}").In(unknownZone);

        ZoneOwnerSummary Owner(ContentZoneDTO zone, Guid owner, string? type, string? title, string slot) => new()
        {
            ZoneNodeId = zone.Version.Node.Id, SlotName = slot, OwnerNodeId = owner, OwnerContentTypeKey = type, OwnerTitle = title
        };
        StubItemIndex(
            [container, live, pending, removed, inOutsideOwner, inGoneOwner, inOwnerless, inUnknown],
            [pageZone, layoutZone, nestedZone, outsideOwnerZone, goneOwnerZone, ownerless],
            new Dictionary<Guid, ZoneOwnerSummary>
            {
                [pageZone.Version.Node.Id] = Owner(pageZone, pageId, "pages", "Home", "Main"),
                [layoutZone.Version.Node.Id] = Owner(layoutZone, layoutId, "pagelayouts", "Default", "Footer"),
                [nestedZone.Version.Node.Id] = Owner(nestedZone, container.Version.Node.Id, ZoneRelations.ItemContentType, "", "Left"),
                [outsideOwnerZone.Version.Node.Id] = Owner(outsideOwnerZone, outsideOwner.Version.Node.Id, ZoneRelations.ItemContentType, "", "Right"),
                [goneOwnerZone.Version.Node.Id] = Owner(goneOwnerZone, goneOwnerId, ZoneRelations.ItemContentType, "", "Gone"),
                [inUnknown.ContentZoneNodeId] = Owner(pageZone, Guid.NewGuid(), null, null, "Lost"),
            },
            [live.Version.Node.Id, pending.Version.Node.Id],
            [pending.Version.Node.Id]);
        _itemStore.GetCurrentDraftAsync(outsideOwner.Version.Node.Id, Arg.Any<CancellationToken>()).Returns(outsideOwner);
        _itemStore.GetCurrentDraftAsync(goneOwnerId, Arg.Any<CancellationToken>()).Returns((ContentZoneItemDTO?)null);

        var index = (ContentZoneItemsIndexViewModel)await ItemsAdmin.GetIndexViewModelAsync(NoQuery);
        var rows = index.Items.ToDictionary(r => r.Id);

        Assert.Multiple(() =>
        {
            Assert.That(index.ZoneId, Is.EqualTo(Guid.Empty));
            Assert.That(index.ZoneName, Is.Empty);
            Assert.That(index.Items, Has.Count.EqualTo(8));

            var c = rows[container.Version.Node.Id];
            Assert.That((c.Label, c.ComponentName, c.ZoneName, c.SlotName, c.Ordinal), Is.EqualTo(("Layout", "Layout", "Main", "Main", 1)));
            Assert.That((c.OwnerKind, c.OwnerNodeId, c.OwnerTitle), Is.EqualTo((ZoneItemOwnerKind.Page, (Guid?)pageId, "Home")));
            Assert.That((c.IsPublished, c.HasPendingChanges, c.IsActive), Is.EqualTo((false, false, true)), "never published: a draft");

            var l = rows[live.Version.Node.Id];
            Assert.That((l.IsPublished, l.HasPendingChanges), Is.EqualTo((true, false)), "the current draft is live");

            var p = rows[pending.Version.Node.Id];
            Assert.That((p.OwnerKind, p.OwnerTitle), Is.EqualTo((ZoneItemOwnerKind.PageLayout, "Default")));
            Assert.That((p.IsPublished, p.HasPendingChanges), Is.EqualTo((true, true)), "a draft that differs from the live version");

            var r = rows[removed.Version.Node.Id];
            Assert.That((r.OwnerKind, r.OwnerNodeId, r.OwnerTitle, r.IsActive), Is.EqualTo((ZoneItemOwnerKind.Item, (Guid?)container.Version.Node.Id, "Layout", false)));

            Assert.That(rows[inOutsideOwner.Version.Node.Id].OwnerTitle, Is.EqualTo("Tabs"), "an owner outside the list is loaded");
            Assert.That(rows[inGoneOwner.Version.Node.Id].OwnerTitle, Is.Empty, "an owner item that is gone");

            var o = rows[inOwnerless.Version.Node.Id];
            Assert.That((o.OwnerKind, o.OwnerNodeId, o.OwnerTitle, o.SlotName), Is.EqualTo((ZoneItemOwnerKind.None, (Guid?)null, "", "")));

            var u = rows[inUnknown.Version.Node.Id];
            Assert.That((u.OwnerKind, u.ZoneName, u.SlotName), Is.EqualTo((ZoneItemOwnerKind.None, "", "Lost")));

            // Grouped by owner, then slot, then position: Home's Main holds the live widget before the container.
            Assert.That(index.Items.Where(i => i.OwnerTitle == "Home").Select(i => i.Id),
                Is.EqualTo(new[] { live.Version.Node.Id, container.Version.Node.Id }));
        });
    }

    [Test]
    public async Task ItemModel_RelatedChildren_AreTheZonesActiveCurrentDrafts()
    {
        var zoneId = Guid.NewGuid();
        var item = Item("C", "{}");
        var removed = Item("Removed", "{}") with { IsActive = false };
        _itemStore.FindCurrentDraftsRelatedAsync(ZoneRelations.Zone, zoneId, Arg.Any<CancellationToken>())
            .Returns(new List<ContentZoneItemDTO> { item, removed });

        var children = await Items.GetRelatedChildrenAsync(ZoneRelations.Zone, zoneId);
        var other = await Items.GetRelatedChildrenAsync("Other", zoneId);

        Assert.Multiple(() =>
        {
            Assert.That(children.Single().Id, Is.EqualTo(item.Version.Node.Id));
            Assert.That(children.Single().Title, Is.EqualTo("C"));
            Assert.That(other, Is.Empty);
        });
    }

    [Test]
    public async Task ItemModel_Reorder_DelegatesToService()
    {
        var zoneId = Guid.NewGuid();
        var ids = new List<Guid> { Guid.NewGuid() };
        _service.ReorderItemsAsync(zoneId, Arg.Any<List<Guid>>(), Arg.Any<CancellationToken>()).Returns(true, false);

        Assert.Multiple(async () =>
        {
            Assert.That(await Items.ReorderRelatedAsync("Other", zoneId, ids),
                Is.EqualTo((false, (string?)IAdminCrudHandler.ReorderNotSupportedMessage)));
            Assert.That(await Items.ReorderRelatedAsync(ZoneRelations.Zone, zoneId, ids), Is.EqualTo((true, (string?)null)));
            Assert.That(await Items.ReorderRelatedAsync(ZoneRelations.Zone, zoneId, ids), Is.EqualTo((false, (string?)"Failed to reorder the items.")));
        });
        await _service.Received(2).ReorderItemsAsync(zoneId, Arg.Is<List<Guid>>(l => l.SequenceEqual(ids)), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task ItemModel_Move_DelegatesToServiceWithTheExpectedVersion()
    {
        var itemId = Guid.NewGuid();
        var zoneId = Guid.NewGuid();
        _service.MoveItemAsync(itemId, zoneId, Arg.Any<int>(), Arg.Any<CancellationToken>(), Arg.Any<int?>()).Returns((true, (string?)null));

        Assert.Multiple(async () =>
        {
            Assert.That(await Items.MoveRelatedAsync("Other", itemId, zoneId, 2, null), Is.EqualTo((false, IAdminCrudHandler.MoveNotSupportedMessage)));
            Assert.That(await Items.MoveRelatedAsync(ZoneRelations.Zone, itemId, zoneId, 2, 7), Is.EqualTo((true, (string?)null)));
            Assert.That(await Items.MoveRelatedAsync(ZoneRelations.Zone, itemId, zoneId, null, null), Is.EqualTo((true, (string?)null)));
        });
        await _service.Received(1).MoveItemAsync(itemId, zoneId, 2, Arg.Any<CancellationToken>(), 7);
        await _service.Received(1).MoveItemAsync(itemId, zoneId, int.MaxValue, Arg.Any<CancellationToken>(), null);
    }

    [Test]
    public async Task GetParentPageNodeForZoneAsync_DelegatesToService()
    {
        var zoneId = Guid.NewGuid();
        var pageId = Guid.NewGuid();
        _service.GetParentPageNodeForZoneAsync(zoneId, Arg.Any<CancellationToken>()).Returns(pageId);

        Assert.That(await _reader.GetParentPageNodeForZoneAsync(zoneId), Is.EqualTo(pageId));
    }

    [Test]
    public async Task GetParentPageNodeForItemAsync_UsesTheItemsZone_AndNullWhenMissing()
    {
        var itemId = Guid.NewGuid();
        var zoneId = Guid.NewGuid();
        var pageId = Guid.NewGuid();
        var item = new ContentZoneItemDTO { Version = new ContentVersion { Node = new ContentNode { Id = itemId } } };
        ZoneRelations.Place(item.Version, zoneId, 0);
        _service.GetItemByNodeIdAsync(itemId, Arg.Any<CancellationToken>()).Returns(item);
        _service.GetParentPageNodeForZoneAsync(zoneId, Arg.Any<CancellationToken>()).Returns(pageId);

        Assert.Multiple(async () =>
        {
            Assert.That(await _reader.GetParentPageNodeForItemAsync(itemId), Is.EqualTo(pageId));
            Assert.That(await _reader.GetParentPageNodeForItemAsync(Guid.NewGuid()), Is.Null);
        });
    }

    [Test]
    public async Task ItemModel_GetUpsert_Variants()
    {
        var item = Item("C", "{}");
        var zone = Zone(item.ContentZoneNodeId, "Main");
        _itemStore.GetCurrentDraftAsync(item.Version.Node.Id, Arg.Any<CancellationToken>()).Returns(item);
        _zoneStore.GetCurrentDraftAsync(item.ContentZoneNodeId, Arg.Any<CancellationToken>()).Returns(zone, (ContentZoneDTO?)null);

        Assert.Multiple(async () =>
        {
            Assert.That(await Items.GetUpsertViewModelAsync(null, NoQuery), Is.InstanceOf<ContentZoneItemUpsertViewModel>());
            Assert.That(((ContentZoneItemUpsertViewModel)(await Items.GetUpsertViewModelAsync(item.Version.Node.Id, NoQuery))!).ZoneName, Is.EqualTo("Main"));
            Assert.That(((ContentZoneItemUpsertViewModel)(await Items.GetUpsertViewModelAsync(item.Version.Node.Id, NoQuery))!).ZoneName, Is.Null);
        });
    }

    [Test]
    public async Task ItemModel_GetUpsert_MissingItem_ReturnsNull()
    {
        _itemStore.GetCurrentDraftAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns((ContentZoneItemDTO?)null);

        Assert.That(await Items.GetUpsertViewModelAsync(Guid.NewGuid(), NoQuery), Is.Null);
    }

    [Test]
    public async Task ItemModel_Create_UnknownOrMissingZone_IsAFieldError()
    {
        var unknown = await Items.SaveUpsertAsync(new ContentZoneItemUpsertViewModel { ComponentName = "C", ContentZoneNodeId = Guid.NewGuid() });
        var missing = await Items.SaveUpsertAsync(new ContentZoneItemUpsertViewModel { ComponentName = "C" });

        Assert.Multiple(() =>
        {
            Assert.That(unknown.ErrorField, Is.EqualTo(nameof(ContentZoneItemUpsertViewModel.ContentZoneNodeId)));
            Assert.That(missing.ErrorField, Is.EqualTo(nameof(ContentZoneItemUpsertViewModel.ContentZoneNodeId)));
        });
        await _service.DidNotReceive().AddItemAsync(Arg.Any<Guid>(), Arg.Any<ContentZoneItemDTO>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task ItemModel_RestoreWithoutAnExpectedVersion_IsTheCheckedRestoreWithNone()
    {
        _itemStore.GetVersionAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns((ContentZoneItemDTO?)null);

        var result = await Items.RestoreVersionAsync(Guid.NewGuid());

        Assert.That(result, Is.EqualTo(new AdminSaveResult(false, IAdminCrudHandler.VersionNotFoundMessage)));
    }

    [Test]
    public async Task ItemModel_TryDelete_ReportsAMissingItem()
    {
        _service.RemoveItemAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(true, false);

        Assert.Multiple(async () =>
        {
            Assert.That(await Items.TryDeleteAsync(Guid.NewGuid()), Is.EqualTo((true, (string?)null, 0)));
            Assert.That(await Items.TryDeleteAsync(Guid.NewGuid()), Is.EqualTo((false, (string?)IContentZoneService.ItemNotFoundMessage, 0)));
        });
    }

    [Test]
    public async Task ChildHandler_SaveChildUpsert_Variants()
    {
        var child = Items;
        var item = Item("C", "{}");
        _itemStore.GetCurrentDraftAsync(item.Version.Node.Id, Arg.Any<CancellationToken>()).Returns(item);
        _service.UpdateItemAsync(Arg.Any<ContentZoneItemDTO>(), Arg.Any<CancellationToken>()).Returns(true, false);

        Assert.Multiple(async () =>
        {
            // no id and invalid parent key -> error
            Assert.That((await child.SaveUpsertAsync(new ContentZoneItemUpsertViewModel { NodeId = null, ComponentName = "C" })).Success, Is.False);
            // id but item missing -> error
            Assert.That((await child.SaveUpsertAsync(new ContentZoneItemUpsertViewModel { NodeId = Guid.NewGuid(), ComponentName = "C" })).Success, Is.False);
            // update success then failure
            Assert.That((await child.SaveUpsertAsync(new ContentZoneItemUpsertViewModel { NodeId = item.Version.Node.Id, ComponentName = "C" })).Success, Is.True);
            Assert.That((await child.SaveUpsertAsync(new ContentZoneItemUpsertViewModel { NodeId = item.Version.Node.Id, ComponentName = "C" })).Success, Is.False);
        });
    }

    [Test]
    public async Task ChildHandler_SaveChildUpsert_StaleExpectedVersion_IsRejectedBeforeSaving()
    {
        var child = Items;
        var item = Item("C", "{}");
        item.Version.VersionNumber = 3;
        _itemStore.GetCurrentDraftAsync(item.Version.Node.Id, Arg.Any<CancellationToken>()).Returns(item);

        var result = await child.SaveUpsertAsync(new ContentZoneItemUpsertViewModel { NodeId = item.Version.Node.Id, ComponentName = "C", ExpectedVersionNumber = 2 });

        Assert.Multiple(() =>
        {
            Assert.That(result.Success, Is.False);
            Assert.That(result.ErrorMessage, Is.EqualTo(ContentStore<ContentZoneItemDTO>.StaleVersionMessage));
        });
        await _service.DidNotReceive().UpdateItemAsync(Arg.Any<ContentZoneItemDTO>(), Arg.Any<CancellationToken>(), Arg.Any<int?>());
    }

    [Test]
    public async Task ChildHandler_SaveChildUpsert_ExpectedVersion_IsPassedToTheStore()
    {
        var child = Items;
        var item = Item("C", "{}");
        item.Version.VersionNumber = 3;
        _itemStore.GetCurrentDraftAsync(item.Version.Node.Id, Arg.Any<CancellationToken>()).Returns(item);
        _service.UpdateItemAsync(Arg.Any<ContentZoneItemDTO>(), Arg.Any<CancellationToken>(), 3).Returns(true, false);
        var vm = new ContentZoneItemUpsertViewModel { NodeId = item.Version.Node.Id, ComponentName = "C", ExpectedVersionNumber = 3 };

        var saved = await child.SaveUpsertAsync(vm);
        // A concurrent write the store's own version check caught.
        var raced = await child.SaveUpsertAsync(vm);

        Assert.Multiple(() =>
        {
            Assert.That(saved.Success, Is.True);
            Assert.That(raced.Success, Is.False);
            Assert.That(raced.ErrorMessage, Is.EqualTo(ContentStore<ContentZoneItemDTO>.StaleVersionMessage));
        });
    }

    [Test]
    public async Task ChildHandler_SaveChildUpsert_ReturnsItemNodeId_OnCreateAndUpdate()
    {
        var child = Items;
        var zoneId = Guid.NewGuid();
        var createdNodeId = Guid.NewGuid();
        var item = Item("C", "{}");
        _itemStore.GetCurrentDraftAsync(item.Version.Node.Id, Arg.Any<CancellationToken>()).Returns(item);
        _service.UpdateItemAsync(Arg.Any<ContentZoneItemDTO>(), Arg.Any<CancellationToken>()).Returns(true);
        _service.AddItemAsync(zoneId, Arg.Any<ContentZoneItemDTO>(), Arg.Any<CancellationToken>())
            .Returns(c =>
            {
                var added = c.Arg<ContentZoneItemDTO>();
                added.Version.Node = new ContentNode { Id = createdNodeId };
                return added;
            });

        var created = await CreateInZoneAsync(zoneId, new ContentZoneItemUpsertViewModel { ComponentName = "C" });
        var updated = await child.SaveUpsertAsync(new ContentZoneItemUpsertViewModel { NodeId = item.Version.Node.Id, ComponentName = "C" });

        Assert.Multiple(() =>
        {
            Assert.That(created.NodeId, Is.EqualTo(createdNodeId));
            Assert.That(updated.NodeId, Is.EqualTo(item.Version.Node.Id));
        });
    }

    [Test]
    public async Task ChildHandler_SaveChildUpsert_TheGateRefusesTheWidget_ReturnsTheRefusal()
    {
        var zoneId = Guid.NewGuid();
        _service.AddItemAsync(zoneId, Arg.Any<ContentZoneItemDTO>(), Arg.Any<CancellationToken>())
            .Returns<ContentZoneItemDTO>(_ => throw new InvalidOperationException("Not here.", new ContentLifecycleDeniedException("Not here.")));

        var result = await CreateInZoneAsync(zoneId, new ContentZoneItemUpsertViewModel { ComponentName = "C" });

        Assert.Multiple(() =>
        {
            Assert.That(result, Is.EqualTo(new AdminSaveResult(false, "Not here.")));
            Assert.That(result.FailureKind, Is.EqualTo(ContentFailureKind.Forbidden));
        });
    }

    [Test]
    public void ChildHandler_CreateTargetOf_IsTheZoneAndTheWidget()
    {
        var zoneId = Guid.NewGuid();

        Assert.That(Items.CreateTargetOf(new ContentZoneItemUpsertViewModel { ContentZoneNodeId = zoneId, ComponentName = "C" }),
            Is.EqualTo(((Guid?)zoneId, "C")));
    }

    [Test]
    public async Task ChildHandler_SaveChildUpsert_MissingComponentName_ReturnsValidationError()
    {
        var child = Items;

        var result = await child.SaveUpsertAsync(new ContentZoneItemUpsertViewModel { NodeId = Guid.NewGuid() });

        Assert.Multiple(() =>
        {
            Assert.That(result.Success, Is.False);
            Assert.That(result.ErrorField, Is.EqualTo("ComponentName"));
            Assert.That(result.ErrorMessage, Is.EqualTo("Component Name is required."));
        });
        await _service.DidNotReceive().AddItemAsync(Arg.Any<Guid>(), Arg.Any<ContentZoneItemDTO>(), Arg.Any<CancellationToken>());
        await _service.DidNotReceive().UpdateItemAsync(Arg.Any<ContentZoneItemDTO>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task ChildHandler_SaveChildUpsert_CreatesNewItem_WhenNoId()
    {
        var child = Items;
        var zoneId = Guid.NewGuid();
        ContentZoneItemDTO? captured = null;
        _service.AddItemAsync(zoneId, Arg.Any<ContentZoneItemDTO>(), Arg.Any<CancellationToken>())
            .Returns(c =>
            {
                captured = c.Arg<ContentZoneItemDTO>();
                captured.Version.Node = new ContentNode { Id = Guid.NewGuid() };
                return captured;
            });
        _service.GetParentPageNodeForZoneAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns((Guid?)null);

        var created = await CreateInZoneAsync(zoneId, new ContentZoneItemUpsertViewModel { NodeId = null, ComponentName = "ContentBlock", ComponentPropertiesJson = "{\"ContentBlockID\":\"x\"}", IsActive = true });

        Assert.Multiple(() =>
        {
            Assert.That(created.Success, Is.True);
            Assert.That(captured!.ContentZoneNodeId, Is.EqualTo(zoneId));
            Assert.That(captured!.ComponentName, Is.EqualTo("ContentBlock"));
            Assert.That(captured!.ComponentPropertiesJson, Is.EqualTo("{\"ContentBlockID\":\"x\"}"));
            Assert.That(captured!.IsActive, Is.True);
        });

        var createdBlank = await CreateInZoneAsync(zoneId, new ContentZoneItemUpsertViewModel { NodeId = null, ComponentName = "ContentBlock", ComponentPropertiesJson = "  " });

        Assert.Multiple(() =>
        {
            Assert.That(createdBlank.Success, Is.True);
            Assert.That(captured!.ComponentPropertiesJson, Is.EqualTo("{}"));
        });
    }

    [Test]
    public async Task ChildHandler_SaveChildUpsert_Create_StoresCanonicalMetadata()
    {
        var child = Items;
        var zoneId = Guid.NewGuid();
        ContentZoneItemDTO? captured = null;
        _service.AddItemAsync(zoneId, Arg.Any<ContentZoneItemDTO>(), Arg.Any<CancellationToken>())
            .Returns(c =>
            {
                captured = c.Arg<ContentZoneItemDTO>();
                captured.Version.Node = new ContentNode { Id = Guid.NewGuid() };
                return captured;
            });

        var result = await CreateInZoneAsync(zoneId, new ContentZoneItemUpsertViewModel
        {
            ComponentName = "ContentBlock",
            MetadataJson = "{\"anchorId\":\"intro\",\"adminNote\":null}"
        });

        Assert.Multiple(() =>
        {
            Assert.That(result.Success, Is.True);
            Assert.That(captured!.MetadataJson, Is.EqualTo("{\"DisplayMode\":\"Single\",\"AnchorId\":\"intro\"}"));
        });
    }

    [Test]
    public async Task ChildHandler_SaveChildUpsert_InvalidMetadata_RejectedBeforeAnyWrite()
    {
        var child = Items;

        var created = await CreateInZoneAsync(Guid.NewGuid(), new ContentZoneItemUpsertViewModel
        {
            ComponentName = "ContentBlock",
            MetadataJson = "{\"anchorId\":\"a onmouseover=alert(1)\"}"
        });
        var updated = await child.SaveUpsertAsync(new ContentZoneItemUpsertViewModel
        {
            NodeId = Guid.NewGuid(),
            ComponentName = "ContentBlock",
            MetadataJson = "not json"
        });

        Assert.Multiple(() =>
        {
            Assert.That(created.Success, Is.False);
            Assert.That(created.ErrorField, Is.EqualTo("AnchorId"));
            Assert.That(updated.Success, Is.False);
            Assert.That(updated.ErrorField, Is.EqualTo("MetadataJson"));
        });
        await _service.DidNotReceive().AddItemAsync(Arg.Any<Guid>(), Arg.Any<ContentZoneItemDTO>(), Arg.Any<CancellationToken>());
        await _service.DidNotReceive().UpdateItemAsync(Arg.Any<ContentZoneItemDTO>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task ChildHandler_SaveChildUpsert_Update_ReplacesOrKeepsMetadata()
    {
        var child = Items;
        var item = Item("C", "{}") with { MetadataJson = "{\"AdminLabel\":\"Old\"}" };
        _itemStore.GetCurrentDraftAsync(item.Version.Node.Id, Arg.Any<CancellationToken>()).Returns(item);
        var saved = new List<ContentZoneItemDTO>();
        _service.UpdateItemAsync(Arg.Do<ContentZoneItemDTO>(saved.Add), Arg.Any<CancellationToken>()).Returns(true);

        await child.SaveUpsertAsync(new ContentZoneItemUpsertViewModel
        {
            NodeId = item.Version.Node.Id, ComponentName = "C", MetadataJson = "{\"adminLabel\":\"New\"}"
        });
        await child.SaveUpsertAsync(new ContentZoneItemUpsertViewModel
        {
            NodeId = item.Version.Node.Id, ComponentName = "C", MetadataJson = "  "
        });

        Assert.Multiple(() =>
        {
            Assert.That(saved[0].MetadataJson, Is.EqualTo("{\"DisplayMode\":\"Single\",\"AdminLabel\":\"New\"}"));
            Assert.That(saved[1].MetadataJson, Is.EqualTo("{\"AdminLabel\":\"Old\"}"));
        });
    }

    [Test]
    public async Task ChildHandler_SaveChildUpsert_Update_StoredListOnWidgetThatDroppedListSupport_IsKept()
    {
        var child = Items;
        _registry.GetByName("C").Returns(new WidgetRegistrationInfo { Name = "C", SupportsList = false });
        var listItem = Item("C", "{}") with { MetadataJson = "{\"DisplayMode\":\"List\"}" };
        var singleItem = Item("C", "{}");
        _itemStore.GetCurrentDraftAsync(listItem.Version.Node.Id, Arg.Any<CancellationToken>()).Returns(listItem);
        _itemStore.GetCurrentDraftAsync(singleItem.Version.Node.Id, Arg.Any<CancellationToken>()).Returns(singleItem);
        _service.UpdateItemAsync(Arg.Any<ContentZoneItemDTO>(), Arg.Any<CancellationToken>()).Returns(true);

        // An item already stored as List can be re-saved unchanged (e.g. an MCP update_child).
        var kept = await child.SaveUpsertAsync(new ContentZoneItemUpsertViewModel
        {
            NodeId = listItem.Version.Node.Id, ComponentName = "C", MetadataJson = "{\"DisplayMode\":\"List\"}"
        });
        // Newly choosing List on a Single item is still rejected.
        var chosen = await child.SaveUpsertAsync(new ContentZoneItemUpsertViewModel
        {
            NodeId = singleItem.Version.Node.Id, ComponentName = "C", MetadataJson = "{\"DisplayMode\":\"List\"}"
        });

        Assert.Multiple(() =>
        {
            Assert.That(kept.Success, Is.True);
            Assert.That(chosen.Success, Is.False);
            Assert.That(chosen.ErrorField, Is.EqualTo("DisplayMode"));
        });
    }

    [Test]
    public async Task ChildHandler_GetChildRestore_HistoricalListOnWidgetWithoutListSupport_RestoresAsSingle()
    {
        var child = Items;
        _registry.GetByName("C").Returns(new WidgetRegistrationInfo { Name = "C", SupportsList = false });
        _registry.GetByName("L").Returns(new WidgetRegistrationInfo { Name = "L", SupportsList = true });

        async Task<string?> Restored(string component, string? historicalJson, string? currentJson)
        {
            var historical = Item(component, "{}") with { MetadataJson = historicalJson };
            var current = historical with { VersionId = Guid.NewGuid(), MetadataJson = currentJson };
            _itemStore.GetVersionAsync(historical.VersionId, Arg.Any<CancellationToken>()).Returns(historical);
            _itemStore.GetCurrentDraftAsync(historical.Version.Node.Id, Arg.Any<CancellationToken>()).Returns(current);
            var vm = (ContentZoneItemUpsertViewModel)(await child.GetRestoreVersionViewModelAsync(historical.VersionId))!;
            return vm.MetadataJson;
        }

        const string list = "{\"DisplayMode\":\"List\",\"AdminLabel\":\"Kept\"}";

        var downgraded = await Restored("C", list, "{}");
        var supported = await Restored("L", list, "{}");
        var grandfathered = await Restored("C", list, list);
        var single = await Restored("C", "{}", "{}");
        var unregistered = await Restored("Gone", list, "{}");

        Assert.Multiple(() =>
        {
            Assert.That(WidgetMetadataJson.Parse(downgraded).DisplayMode, Is.EqualTo(WidgetDisplayMode.Single));
            Assert.That(WidgetMetadataJson.Parse(downgraded).AdminLabel, Is.EqualTo("Kept"));
            Assert.That(supported, Is.EqualTo(list));
            Assert.That(grandfathered, Is.EqualTo(list));
            Assert.That(single, Is.EqualTo("{}"));
            Assert.That(WidgetMetadataJson.Parse(unregistered).DisplayMode, Is.EqualTo(WidgetDisplayMode.Single));
        });
    }

    [Test]
    public async Task ChildHandler_DeleteChild_And_VersionHistory_Restore_DeleteVersion()
    {
        var child = Items;
        var item = Item("C", "{}");
        _itemStore.GetCurrentDraftAsync(item.Version.Node.Id, Arg.Any<CancellationToken>()).Returns(item);
        _service.RemoveItemAsync(item.Version.Node.Id, Arg.Any<CancellationToken>()).Returns(true);
        _service.GetParentPageNodeForZoneAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns((Guid?)null);

        Assert.That(await child.DeleteAsync(item.Version.Node.Id), Is.True);

        _itemStore.GetAllVersionsAsync(item.Version.Node.Id, Arg.Any<CancellationToken>()).Returns(new List<ContentZoneItemDTO> { item });
        Assert.That(await child.GetVersionHistoryViewModelAsync(item.Version.Node.Id), Is.Not.Null);

        _itemStore.GetVersionAsync(item.VersionId, Arg.Any<CancellationToken>()).Returns(item);
        Assert.That(await child.GetRestoreVersionViewModelAsync(item.VersionId), Is.Not.Null);

        _itemStore.DeleteVersionAsync(item.VersionId, Arg.Any<CancellationToken>()).Returns(true);
        Assert.That(await child.DeleteVersionAsync(item.VersionId), Is.True);

    }

    // --- Page history: one-step restore, history guard ---

    [Test]
    public async Task ChildHandler_VersionHistory_UntranslatedWidgetFallsBackToItsParentCulture()
    {
        var scope = new ContentVariantScope();
        var site = Substitute.For<ISiteContext>();
        site.Cultures.Returns(
        [
            new SiteCultureInfo("en", true, 0),
            new SiteCultureInfo("fr", false, 1),
            new SiteCultureInfo("fr-ca", false, 2)
        ]);
        var model = new ContentZoneModel(_service, _zoneStore, _itemStore, _registry, _routeRegistration, _slotDiscovery, new ContentWriteServices(_changeSetScope, TestSupport.AcceptingBinder(), TestSupport.PassThroughDeletes(),
                variantScope: scope, sites: site));
        var item = Item("C", "{}");
        item.Version.Culture = "fr";
        var nodeId = Guid.NewGuid();
        _itemStore.GetAllVersionsAsync(nodeId, Arg.Any<CancellationToken>()).Returns(new List<ContentZoneItemDTO> { item });
        var handler = new ContentZoneItemModel(model, variantScope: scope);

        VersionHistoryViewModel? history;
        using (scope.Use(new ContentVariant("fr-ca", string.Empty)))
            history = await handler.GetVersionHistoryViewModelAsync(nodeId);

        Assert.Multiple(() =>
        {
            Assert.That(history, Is.Not.Null);
            Assert.That(history!.Versions, Has.Count.EqualTo(1));
        });
    }

    [Test]
    public async Task ChildHandler_DeleteVariantAsync_LastRemainingVariant_DeletesTheItemNode()
    {
        var scope = new ContentVariantScope();
        var nodeId = Guid.NewGuid();
        var frItem = Item("C", "{}");
        frItem.Version.Culture = "fr";
        frItem.Version.State = ContentVersionState.Draft;
        _itemStore.GetAllVersionsAsync(nodeId, Arg.Any<CancellationToken>()).Returns([frItem]);
        _service.DeleteItemAsync(nodeId, Arg.Any<CancellationToken>()).Returns(true);
        var handler = new ContentZoneItemModel(_model, variantScope: scope);

        var deleted = await handler.DeleteVariantAsync(nodeId, "fr", string.Empty);

        Assert.Multiple(() =>
        {
            Assert.That(deleted.Success, Is.True);
            Assert.That(deleted.ErrorMessage, Is.EqualTo(IAdminCrudHandler.LastVariantDeletedMessage));
            Assert.That(() => _service.Received(1).DeleteItemAsync(nodeId, Arg.Any<CancellationToken>()), Throws.Nothing);
            Assert.That(() => _itemStore.DidNotReceive().DeleteVariantAsync(Arg.Any<Guid>(), Arg.Any<ContentVariant>(), Arg.Any<CancellationToken>()), Throws.Nothing);
        });
    }

    [Test]
    public async Task ChildHandler_DeleteVariantAsync_OrdinaryVariant_KeepsTheItem()
    {
        var scope = new ContentVariantScope();
        var nodeId = Guid.NewGuid();
        var defaultItem = Item("C", "{}");
        var frItem = Item("C", "{}");
        frItem.Version.Culture = "fr";
        frItem.Version.State = ContentVersionState.Draft;
        _itemStore.GetAllVersionsAsync(nodeId, Arg.Any<CancellationToken>()).Returns([defaultItem, frItem]);
        _itemStore.DeleteVariantAsync(nodeId, new ContentVariant("fr", string.Empty), Arg.Any<CancellationToken>())
            .Returns(new ContentWriteResult(true));
        var handler = new ContentZoneItemModel(_model, variantScope: scope);

        var deleted = await handler.DeleteVariantAsync(nodeId, "fr", string.Empty);

        Assert.Multiple(() =>
        {
            Assert.That(deleted.Success, Is.True);
            Assert.That(deleted.ErrorMessage, Is.Null);
            Assert.That(() => _service.DidNotReceive().DeleteItemAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()), Throws.Nothing);
        });
    }

    [Test]
    public async Task ChildHandler_DeleteVariantAsync_LiveMissingOrDefault_IsRefused()
    {
        var scope = new ContentVariantScope();
        var nodeId = Guid.NewGuid();
        var frLive = Item("C", "{}");
        frLive.Version.Culture = "fr";
        frLive.Version.State = ContentVersionState.Published;
        _itemStore.GetAllVersionsAsync(nodeId, Arg.Any<CancellationToken>()).Returns([frLive]);
        var handler = new ContentZoneItemModel(_model, variantScope: scope);

        var live = await handler.DeleteVariantAsync(nodeId, "fr", string.Empty);
        var missing = await handler.DeleteVariantAsync(nodeId, "de", string.Empty);
        var defaultVariant = await handler.DeleteVariantAsync(nodeId, string.Empty, string.Empty);

        Assert.Multiple(() =>
        {
            Assert.That(live.Success, Is.False);
            Assert.That(live.ErrorMessage, Is.EqualTo(ContentStore<ContentZoneItemDTO>.LiveVariantDeleteMessage));
            Assert.That(missing.Success, Is.False);
            Assert.That(missing.ErrorMessage, Is.EqualTo(ContentStore<ContentZoneItemDTO>.VariantNotFoundMessage));
            Assert.That(defaultVariant.Success, Is.False);
            Assert.That(defaultVariant.ErrorMessage, Is.EqualTo(ContentStore<ContentZoneItemDTO>.DefaultVariantDeleteMessage));
            Assert.That(() => _service.DidNotReceive().DeleteItemAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()), Throws.Nothing);
        });
    }

    [Test]
    public async Task ChildHandler_VersionHistory_NoVersionInAnyFallback_ReturnsNull()
    {
        var scope = new ContentVariantScope();
        var handler = new ContentZoneItemModel(_model, variantScope: scope);
        _itemStore.GetAllVersionsAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(new List<ContentZoneItemDTO>());

        VersionHistoryViewModel? history;
        using (scope.Use(new ContentVariant("fr", string.Empty)))
            history = await handler.GetVersionHistoryViewModelAsync(Guid.NewGuid());

        Assert.That(history, Is.Null);
    }

    [Test]
    public async Task ChildHandler_VersionHistory_ReportsTheCurrentDraftsVersionNumber()
    {
        var child = Items;
        var archived = Item("C", "{}") with { };
        archived.Version.IsCurrentDraft = false;
        var current = Item("C", "{}");
        current.Version.IsCurrentDraft = true;
        current.Version.VersionNumber = 4;
        var nodeId = Guid.NewGuid();
        _itemStore.GetAllVersionsAsync(nodeId, Arg.Any<CancellationToken>())
            .Returns(new List<ContentZoneItemDTO> { current, archived }, new List<ContentZoneItemDTO> { archived });

        var withDraft = await child.GetVersionHistoryViewModelAsync(nodeId);
        var withoutDraft = await child.GetVersionHistoryViewModelAsync(nodeId);

        Assert.Multiple(() =>
        {
            Assert.That(withDraft!.CurrentVersionNumber, Is.EqualTo(4));
            Assert.That(withoutDraft!.CurrentVersionNumber, Is.Null);
        });
    }

    [TestCase("Titled", null, "Titled")]
    [TestCase("", "{\"AdminLabel\":\"Hero\"}", "Hero")]
    [TestCase("", "{}", "C")]
    public async Task ChildHandler_VersionHistory_TitleFallsBackToAdminLabelThenComponent(string title, string? metadata, string expected)
    {
        var child = Items;
        var item = Item("C", "{}") with { MetadataJson = metadata };
        item.Version.Title = title;
        var nodeId = Guid.NewGuid();
        _itemStore.GetAllVersionsAsync(nodeId, Arg.Any<CancellationToken>()).Returns(new List<ContentZoneItemDTO> { item });

        var vm = await child.GetVersionHistoryViewModelAsync(nodeId);

        Assert.That(vm!.ItemTitle, Is.EqualTo(expected));
    }

    [Test]
    public async Task ChildHandler_RestoreChildVersion_UnknownVersionOrItem_IsReported()
    {
        var child = Items;
        var historical = Item("C", "{}");
        _itemStore.GetVersionAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns((ContentZoneItemDTO?)null);
        var unknownVersion = await child.RestoreVersionAsync(Guid.NewGuid(), null);

        _itemStore.GetVersionAsync(historical.VersionId, Arg.Any<CancellationToken>()).Returns(historical);
        _itemStore.GetCurrentDraftAsync(historical.Version.Node.Id, Arg.Any<CancellationToken>()).Returns((ContentZoneItemDTO?)null);
        var unknownItem = await child.RestoreVersionAsync(historical.VersionId, null);

        Assert.Multiple(() =>
        {
            Assert.That(unknownVersion, Is.EqualTo(new AdminSaveResult(false, IAdminCrudHandler.VersionNotFoundMessage)));
            Assert.That(unknownItem, Is.EqualTo(new AdminSaveResult(false, IContentZoneService.ItemNotFoundMessage)));
        });
        await _service.DidNotReceive().RestoreItemVersionAsync(Arg.Any<Guid>(), Arg.Any<string?>(), Arg.Any<int?>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task ChildHandler_RestoreChildVersion_RestoresWithNormalizedMetadata_ThenSyncsGlobalRoutes()
    {
        var child = Items;
        _registry.GetByName("C").Returns(new WidgetRegistrationInfo { Name = "C", SupportsList = false });
        var historical = Item("C", "{}") with { MetadataJson = "{\"DisplayMode\":\"List\"}" };
        var current = historical with { VersionId = Guid.NewGuid(), MetadataJson = "{}" };
        _itemStore.GetVersionAsync(historical.VersionId, Arg.Any<CancellationToken>()).Returns(historical);
        _itemStore.GetCurrentDraftAsync(historical.Version.Node.Id, Arg.Any<CancellationToken>()).Returns(current);
        _service.RestoreItemVersionAsync(historical.VersionId, Arg.Any<string?>(), 2, Arg.Any<CancellationToken>())
            .Returns((true, (string?)null));
        _service.GetParentPageNodeForZoneAsync(historical.ContentZoneNodeId, Arg.Any<CancellationToken>()).Returns((Guid?)null);

        var result = await child.RestoreVersionAsync(historical.VersionId, 2);

        Assert.That(result, Is.EqualTo(new AdminSaveResult(true, NodeId: historical.Version.Node.Id)));
        await _service.Received(1).RestoreItemVersionAsync(historical.VersionId,
            Arg.Is<string?>(m => WidgetMetadataJson.Parse(m).DisplayMode == WidgetDisplayMode.Single), 2, Arg.Any<CancellationToken>());
        await _routeRegistration.Received(1).TryRegisterWidgetRoutesAsync("C", historical.Version.Node.Id, null, true, null, Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task ChildHandler_RestoreChildVersion_Refused_ReturnsTheReasonAndTouchesNoRoutes()
    {
        var child = Items;
        var historical = Item("C", "{}");
        _itemStore.GetVersionAsync(historical.VersionId, Arg.Any<CancellationToken>()).Returns(historical);
        _itemStore.GetCurrentDraftAsync(historical.Version.Node.Id, Arg.Any<CancellationToken>()).Returns(historical);
        _service.RestoreItemVersionAsync(Arg.Any<Guid>(), Arg.Any<string?>(), Arg.Any<int?>(), Arg.Any<CancellationToken>())
            .Returns((false, IContentZoneService.RestoreZoneMissingMessage));

        var result = await child.RestoreVersionAsync(historical.VersionId, null);

        Assert.That(result, Is.EqualTo(new AdminSaveResult(false, IContentZoneService.RestoreZoneMissingMessage)));
        await _routeRegistration.DidNotReceive().TryRegisterWidgetRoutesAsync(
            Arg.Any<string>(), Arg.Any<Guid>(), Arg.Any<Guid?>(), Arg.Any<bool>(), Arg.Any<string?>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task ChildHandler_TryDeleteChildVersion_InPageHistory_IsRefused()
    {
        var child = Items;
        var versionId = Guid.NewGuid();
        const string inHistory = "This version is part of the page history entry from 2026-10-01 09:30 UTC.";
        _deletionHook.RefuseAsync(versionId, Arg.Any<CancellationToken>()).Returns(inHistory);

        var (success, error) = await child.TryDeleteVersionAsync(versionId);
        var deleted = await child.DeleteVersionAsync(versionId);

        Assert.Multiple(() =>
        {
            Assert.That(success, Is.False);
            Assert.That(error, Is.EqualTo(inHistory));
            Assert.That(deleted, Is.False);
        });
        await _itemStore.DidNotReceive().DeleteVersionAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task ChildHandler_TryDeleteChildVersion_NotInHistory_DeletesOrExplains()
    {
        var child = Items;
        _itemStore.DeleteVersionAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(true, false);

        var deleted = await child.TryDeleteVersionAsync(Guid.NewGuid());
        var refused = await child.TryDeleteVersionAsync(Guid.NewGuid());

        Assert.Multiple(() =>
        {
            Assert.That(deleted, Is.EqualTo((true, (string?)null)));
            Assert.That(refused, Is.EqualTo((false, IAdminCrudHandler.VersionNotDeletedMessage)));
        });
    }

    [Test]
    public async Task RestoreItemVersionAsync_DelegatesToTheZoneService()
    {
        var versionId = Guid.NewGuid();
        _service.RestoreItemVersionAsync(versionId, "{}", 3, Arg.Any<CancellationToken>()).Returns((true, (string?)null));

        Assert.That(await _model.RestoreItemVersionAsync(versionId, "{}", 3), Is.EqualTo((true, (string?)null)));
    }

    // --- Registry handler ---

    [Test]
    public async Task RegistryHandler_GetAll_Json()
    {
        _registry.GetAllComponents().Returns(new List<WidgetRegistrationInfo>
        {
            new() { Name = "C", DisplayName = "C", Description = "d", Category = "General" }
        });

        Assert.That(await _admin.RegistryHandler!.GetAllAsync(), Is.InstanceOf<JsonResult>());
    }

    [Test]
    public async Task RegistryHandler_GetProperties_EmptyNameAndNotFound()
    {
        _registry.GetByName("X").Returns((WidgetRegistrationInfo?)null);

        var blank = await _admin.RegistryHandler!.GetPropertiesAsync(" ");
        var unknown = await _admin.RegistryHandler!.GetPropertiesAsync("X");

        Assert.Multiple(() =>
        {
            Assert.That(blank, Is.InstanceOf<BadRequestObjectResult>());
            Assert.That(unknown, Is.InstanceOf<NotFoundObjectResult>());
        });
    }

    [Test]
    public async Task RegistryHandler_GetProperties_ViewPickerWithAndWithoutViews_AndPlainProperty()
    {
        _registry.GetByName("C").Returns(new WidgetRegistrationInfo
        {
            Name = "C",
            DisplayName = "C",
            Category = "General",
            Properties = new List<FormPropertyInfo>
            {
                new() { Name = "WithViews", EditorType = EditorType.ViewPicker, ViewComponentName = "Has", Order = 1 },
                new() { Name = "NoViews", EditorType = EditorType.ViewPicker, ViewComponentName = "Empty", Order = 2 },
                new() { Name = "Plain", EditorType = EditorType.Text, Order = 3 },
            }
        });
        _viewDiscovery.GetAvailableViews("Has", WebWayCMS.Attributes.WidgetRenderMode.View).Returns(new[] { "Default" });
        _viewDiscovery.GetAvailableViews("Empty", WebWayCMS.Attributes.WidgetRenderMode.View).Returns(Array.Empty<string>());

        Assert.That(await _admin.RegistryHandler!.GetPropertiesAsync("C"), Is.InstanceOf<JsonResult>());
    }

    [Test]
    public async Task RegistryHandler_GetForm_EmptyName_ReturnsBadRequest()
    {
        Assert.That(await _admin.RegistryHandler!.GetFormAsync("  ", null), Is.InstanceOf<BadRequestObjectResult>());
    }

    [Test]
    public async Task RegistryHandler_GetForm_NotFound_ReturnsNotFound()
    {
        _registry.GetByName("X").Returns((WidgetRegistrationInfo?)null);

        Assert.That(await _admin.RegistryHandler!.GetFormAsync("X", null), Is.InstanceOf<NotFoundObjectResult>());
    }

    [Test]
    public async Task RegistryHandler_GetForm_NoConfigTypeName_ReturnsPartialViewWithNullModel()
    {
        _registry.GetByName("Plain").Returns(new WidgetRegistrationInfo
        {
            Name = "Plain",
            ConfigurationTypeName = null
        });

        var result = await _admin.RegistryHandler!.GetFormAsync("Plain", null);

        Assert.That(result, Is.InstanceOf<PartialViewResult>());
        Assert.That(((PartialViewResult)result).ViewData!.Model, Is.Null);
    }

    [Test]
    public async Task RegistryHandler_GetForm_UnresolvableConfigTypeName_ReturnsPartialViewWithNullModel()
    {
        _registry.GetByName("Bad").Returns(new WidgetRegistrationInfo
        {
            Name = "Bad",
            ConfigurationTypeName = "NonExistent.Type.Name.ForTest"
        });

        var result = await _admin.RegistryHandler!.GetFormAsync("Bad", null);

        Assert.That(result, Is.InstanceOf<PartialViewResult>());
        Assert.That(((PartialViewResult)result).ViewData!.Model, Is.Null);
    }

    [Test]
    public async Task RegistryHandler_GetForm_WithDisplayMode_PassesItToTheForm()
    {
        _registry.GetByName("Typed").Returns(new WidgetRegistrationInfo
        {
            Name = "Typed",
            ConfigurationTypeName = typeof(SampleZoneConfig).FullName
        });

        var withMode = (PartialViewResult)await _admin.RegistryHandler!.GetFormAsync("Typed", null, WidgetDisplayMode.List);
        var withoutMode = (PartialViewResult)await _admin.RegistryHandler!.GetFormAsync("Typed", null);

        Assert.Multiple(() =>
        {
            Assert.That(withMode.ViewData!["DynamicForm:DisplayMode"], Is.EqualTo(WidgetDisplayMode.List));
            Assert.That(withoutMode.ViewData!.ContainsKey("DynamicForm:DisplayMode"), Is.False);
        });
    }

    [Test]
    public async Task RegistryHandler_GetProperties_ReportsSupportsListAndDisplayModes()
    {
        _registry.GetByName("L").Returns(new WidgetRegistrationInfo
        {
            Name = "L",
            SupportsList = true,
            Properties = new List<FormPropertyInfo>
            {
                new() { Name = "Heading", Label = "Heading", EditorType = EditorType.Text, DisplayModes = WidgetDisplayMode.List },
            }
        });

        var json = System.Text.Json.JsonSerializer.Serialize(((JsonResult)await _admin.RegistryHandler!.GetPropertiesAsync("L")).Value);

        Assert.Multiple(() =>
        {
            Assert.That(json, Does.Contain("\"supportsList\":true"));
            Assert.That(json, Does.Contain("\"displayModes\":\"list\""));
        });
    }

    [Test]
    public async Task RegistryHandler_GetForm_WithConfigTypeName_ReturnsPartialViewWithInstance()
    {
        _registry.GetByName("Typed").Returns(new WidgetRegistrationInfo
        {
            Name = "Typed",
            ConfigurationTypeName = typeof(SampleZoneConfig).FullName
        });

        var result = await _admin.RegistryHandler!.GetFormAsync("Typed", null);

        Assert.That(result, Is.InstanceOf<PartialViewResult>());
        Assert.That(((PartialViewResult)result).ViewData!.Model, Is.TypeOf<SampleZoneConfig>());
    }

    [Test]
    public async Task RegistryHandler_GetForm_CoreAssemblyType_ResolvedDirectly()
    {
        _registry.GetByName("Core").Returns(new WidgetRegistrationInfo
        {
            Name = "Core",
            ConfigurationTypeName = typeof(WebWayCMS.Models.Page.PageTreeNode).FullName
        });

        var result = await _admin.RegistryHandler!.GetFormAsync("Core", null);

        Assert.That(result, Is.InstanceOf<PartialViewResult>());
    }

    // ResolveType private method coverage via reflection

    [Test]
    public void ResolveType_NullOrWhitespace_ReturnsNull()
    {
        var method = typeof(ContentZoneModel).GetMethod("ResolveType",
            BindingFlags.NonPublic | BindingFlags.Static)!;
        Assert.That(method, Is.Not.Null);

        Assert.Multiple(() =>
        {
            Assert.That(method.Invoke(null, new object?[] { null }), Is.Null);
            Assert.That(method.Invoke(null, new object?[] { "  " }), Is.Null);
            Assert.That(method.Invoke(null, new object?[] { "" }), Is.Null);
        });
    }

    [Test]
    public void ResolveType_TypeFoundByGetType_ReturnsType()
    {
        var method = typeof(ContentZoneModel).GetMethod("ResolveType",
            BindingFlags.NonPublic | BindingFlags.Static)!;
        var typeName = typeof(WebWayCMS.Models.Page.PageModel).FullName;
        Assert.That(typeName, Is.Not.Null);

        var result = method.Invoke(null, new object?[] { typeName });

        Assert.That(result, Is.EqualTo(typeof(WebWayCMS.Models.Page.PageModel)));
    }

    [Test]
    public void ResolveType_TypeNotFoundAnywhere_ReturnsNull()
    {
        var method = typeof(ContentZoneModel).GetMethod("ResolveType",
            BindingFlags.NonPublic | BindingFlags.Static)!;

        var result = method.Invoke(null, new object?[] { "NonExistent.Type.Name.ForTest" });

        Assert.That(result, Is.Null);
    }

    [Test]
    public async Task GetPageZoneSlotsAsync_MapsAssignmentsOrderedBySlotName()
    {
        var pageId = Guid.NewGuid();
        Guid main = Guid.NewGuid(), aside = Guid.NewGuid();
        _service.GetOwnedZonesForPageAsync(pageId, Arg.Any<CancellationToken>()).Returns(new List<OwnedZone>
        {
            new() { SlotName = "main", ZoneNodeId = main, ParentPageNodeId = pageId },
            new() { SlotName = "Aside", ZoneNodeId = aside, ParentPageNodeId = pageId },
        });

        var slots = await _reader.GetPageZoneSlotsAsync(pageId);

        Assert.That(slots, Is.EqualTo(new[] { new PageZoneSlot("Aside", aside), new PageZoneSlot("main", main) }));
    }

    [Test]
    public async Task ChildHandler_PageZoneItem_DefersRouteRegistrationToPagePublish()
    {
        var child = Items;
        var zoneId = Guid.NewGuid();
        _service.AddItemAsync(zoneId, Arg.Any<ContentZoneItemDTO>(), Arg.Any<CancellationToken>())
            .Returns(c =>
            {
                var item = c.Arg<ContentZoneItemDTO>();
                item.Version.Node = new ContentNode { Id = Guid.NewGuid() };
                return item;
            });
        _service.GetParentPageNodeForZoneAsync(zoneId, Arg.Any<CancellationToken>()).Returns(Guid.NewGuid());

        var created = await CreateInZoneAsync(zoneId, new ContentZoneItemUpsertViewModel { ComponentName = "ContentBlock", ComponentPropertiesJson = "{}", IsActive = true });

        Assert.That(created.Success, Is.True);
        await _routeRegistration.DidNotReceive().TryRegisterWidgetRoutesAsync(
            Arg.Any<string>(), Arg.Any<Guid>(), Arg.Any<Guid?>(), Arg.Any<bool>(), Arg.Any<string?>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task ChildHandler_GlobalZoneItem_RegistersRoutesWithoutAPage()
    {
        var child = Items;
        var zoneId = Guid.NewGuid();
        var itemNodeId = Guid.NewGuid();
        _service.AddItemAsync(zoneId, Arg.Any<ContentZoneItemDTO>(), Arg.Any<CancellationToken>())
            .Returns(c =>
            {
                var item = c.Arg<ContentZoneItemDTO>();
                item.Version.Node = new ContentNode { Id = itemNodeId };
                return item;
            });
        _service.GetParentPageNodeForZoneAsync(zoneId, Arg.Any<CancellationToken>()).Returns((Guid?)null);

        await CreateInZoneAsync(zoneId, new ContentZoneItemUpsertViewModel { ComponentName = "ContentBlock", ComponentPropertiesJson = "{}", IsActive = true });

        await _routeRegistration.Received(1).TryRegisterWidgetRoutesAsync("ContentBlock", itemNodeId, null, true, null, Arg.Any<CancellationToken>());
    }

    public sealed class SanitizeTestConfig
    {
        [FormProperty(Label = "Body", EditorType = EditorType.RichText)]
        public string Body { get; set; } = string.Empty;
    }

    [Test]
    public async Task SanitizeProperties_RegisteredComponentWithRichText_SanitizesHtml()
    {
        _registry.GetByName("SanitizeWidget").Returns(new WidgetRegistrationInfo
        {
            Name = "SanitizeWidget",
            ConfigurationTypeName = typeof(SanitizeTestConfig).FullName
        });

        var result = await _model.SanitizePropertiesAsync("SanitizeWidget",
            """{"Body": "<p>Safe</p><script>alert('xss')</script>"}""", default);

        Assert.That(result, Does.Contain("Safe"));
        Assert.That(result, Does.Not.Contain("script"));
    }

    [Test]
    public async Task GetApiListAsync_TitlesByVersionTitleElseName()
    {
        _zoneStore.GetAllCurrentDraftsAsync(Arg.Any<CancellationToken>()).Returns(new List<ContentZoneDTO>
        {
            new ContentZoneDTO { Name = "named", Version = new ContentVersion { Node = new ContentNode { Id = Guid.NewGuid() }, Title = "" } },
            new ContentZoneDTO { Name = "n", Version = new ContentVersion { Node = new ContentNode { Id = Guid.NewGuid() }, Title = "HasTitle" } },
        });

        Assert.That(Titles(await _admin.GetApiListAsync()), Is.EqualTo(new object?[] { "named", "HasTitle" }));
    }

    private static List<object?> Titles(IEnumerable<object> list)
        => list.Select(o => o.GetType().GetProperty("title")!.GetValue(o)).ToList();

    [Test]
    public async Task ItemModel_Index_PagesTheItems_AndReadsOnlyTheirZones()
    {
        var zone = Zone(name: "Main");
        var other = Zone(name: "Other");
        var first = Item("RichText", "{}").In(zone.Version.Node.Id);
        var second = Item("Image", "{}").In(other.Version.Node.Id);
        StubItemIndex([first, second], [zone, other]);

        var index = (ContentZoneItemsIndexViewModel)await ItemsAdmin.GetIndexViewModelAsync(PagingQuery.For(1, 1));

        Assert.Multiple(() =>
        {
            Assert.That(index.Items.Single().Id, Is.EqualTo(second.Version.Node.Id));
            Assert.That(index.Items.Single().ZoneName, Is.EqualTo("Other"));
            Assert.That((index.Paging.Total, index.Paging.Skip, index.Paging.Take), Is.EqualTo((2, 1, 1)));
        });
    }

    [Test]
    public async Task GetIndexViewModelAsync_PageFilter_PagesThePagesZones()
    {
        var pageId = Guid.NewGuid();
        _service.GetAllByPageAsync(pageId, Arg.Any<CancellationToken>()).Returns(new List<ContentZoneDTO> { Zone(), Zone(), Zone() });
        _routeService.GetByOwningContentAsync(pageId, Arg.Any<CancellationToken>()).Returns(new List<CMSRouteDTO>());
        _service.GetZoneNodeIdsWithChildrenAsync(Arg.Any<IEnumerable<Guid>>(), Arg.Any<CancellationToken>()).Returns(new HashSet<Guid>());
        _service.GetAssignmentCountsByNodeIdAsync(Arg.Any<IEnumerable<Guid>>(), Arg.Any<CancellationToken>()).Returns(new Dictionary<Guid, int>());
        var query = new QueryCollection(new Dictionary<string, Microsoft.Extensions.Primitives.StringValues>
        {
            ["pageId"] = pageId.ToString(), ["skip"] = "2", ["take"] = "2",
        });

        var index = (ContentZoneIndexViewModel)await _admin.GetIndexViewModelAsync(query);

        Assert.That((index.Zones.Count, index.Paging.Total, index.Paging.HasPrevious), Is.EqualTo((1, 3, true)));
    }

    [Test]
    public async Task GetItemByNodeIdAsync_UntranslatedItemInATranslation_FallsBackToTheDefaultsDraft()
    {
        var scope = new WebWayCMS.Data.Services.Variants.ContentVariantScope();
        var model = new ContentZoneModel(_service, _zoneStore, _itemStore, _registry, _routeRegistration, _slotDiscovery, new ContentWriteServices(_changeSetScope, TestSupport.AcceptingBinder(), TestSupport.PassThroughDeletes(), variantScope: scope));
        var nodeId = Guid.NewGuid();
        var english = new ContentZoneItemDTO { ComponentName = "En" };
        WebWayCMS.Data.Services.Variants.ContentVariant? readIn = null;
        _itemStore.GetCurrentDraftAsync(nodeId, Arg.Any<CancellationToken>())
            .Returns(_ =>
            {
                readIn = scope.Current;
                return readIn == WebWayCMS.Data.Services.Variants.ContentVariant.Default ? english : null;
            });

        ContentZoneItemDTO? shown;
        using (scope.Use(new WebWayCMS.Data.Services.Variants.ContentVariant("fr", string.Empty)))
            shown = await model.GetItemByNodeIdAsync(nodeId);
        var missing = await model.GetItemByNodeIdAsync(Guid.NewGuid());

        Assert.Multiple(() =>
        {
            Assert.That(shown, Is.SameAs(english));
            Assert.That(missing, Is.Null);
        });
    }

    [Test]
    public async Task GetItemByNodeIdAsync_ItemInAChildCulture_ShowsTheParentCulturesDraft()
    {
        var scope = new WebWayCMS.Data.Services.Variants.ContentVariantScope();
        var sites = Substitute.For<WebWayCMS.Data.Services.Sites.ISiteContext>();
        sites.Cultures.Returns(
        [
            new WebWayCMS.Data.Services.Sites.SiteCultureInfo("en", true, 0),
            new WebWayCMS.Data.Services.Sites.SiteCultureInfo("fr", false, 1),
            new WebWayCMS.Data.Services.Sites.SiteCultureInfo("fr-ca", false, 2)
        ]);
        var model = new ContentZoneModel(_service, _zoneStore, _itemStore, _registry, _routeRegistration, _slotDiscovery, new ContentWriteServices(_changeSetScope, TestSupport.AcceptingBinder(), TestSupport.PassThroughDeletes(),
                variantScope: scope, sites: sites));
        var nodeId = Guid.NewGuid();
        var french = new ContentZoneItemDTO { ComponentName = "Fr" };
        var english = new ContentZoneItemDTO { ComponentName = "En" };
        _itemStore.GetCurrentDraftAsync(nodeId, Arg.Any<CancellationToken>())
            .Returns(_ => scope.Current.Culture switch { "fr" => french, "" => english, _ => null });

        ContentZoneItemDTO? shown;
        using (scope.Use(new WebWayCMS.Data.Services.Variants.ContentVariant("fr-ca", string.Empty)))
            shown = await model.GetItemByNodeIdAsync(nodeId);

        Assert.That(shown, Is.SameAs(french));
    }
}
