using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.Lifecycle;
using WebWayCMS.Data.Services.PageSets;

namespace WebWayCMS.Data.Tests.Lifecycle;

/// <summary>Every <see cref="ContentZoneService"/> write runs through the lifecycle gate, named for its item and root.</summary>
[TestFixture]
public class ContentZoneServiceLifecycleTests
{
    private const string Denied = "Not today.";

    private CmsDbContext _ctx = null!;
    private CapturingContentLifecycle _lifecycle = null!;
    private ContentZoneService _service = null!;
    private Guid _page;
    private Guid _zone;

    [SetUp]
    public async Task SetUp()
    {
        _ctx = TestContexts.Cms(TestContexts.NewDb());
        _lifecycle = new CapturingContentLifecycle();
        var rc = new TestReadContext(ContentReadMode.Draft);
        var user = new DefaultContentUserContext();
        var scope = new ChangeSetScope(_ctx, user);
        _service = new ContentZoneService(
            _ctx,
            new ContentStore<ContentZoneDTO>(_ctx, rc, scope, user, "contentzones"),
            new ContentStore<ContentZoneItemDTO>(_ctx, rc, scope, user, "contentzoneitems"),
            rc,
            scope,
            Substitute.For<ICMSRouteService>(),
            new PageZoneTree(_ctx),
            Substitute.For<IPageSetRecorder>(),
            lifecycle: _lifecycle);

        _page = Guid.NewGuid();
        _zone = Guid.NewGuid();
        await ZoneFixture.SeedAsync(_ctx, new ZoneAssignment { ContentZoneNodeId = _zone, ParentPageNodeId = _page, SlotName = "Main" });
    }

    [TearDown]
    public void TearDown() => _ctx.Dispose();

    private static ContentZoneItemDTO NewItem() => new()
    {
        ComponentName = "ContentBlock",
        IsActive = true,
        ComponentPropertiesJson = "{}",
        Version = new ContentVersion { Title = "Block", Node = new ContentNode() }
    };

    private async Task<Guid> AddItemAsync()
    {
        var item = await _service.AddItemAsync(_zone, NewItem());
        _lifecycle.Runs.Clear();
        return item.Version.NodeId;
    }

    private ContentOperation Only() => _lifecycle.Runs.Single().Operation;

    [Test]
    public async Task AddItemAsync_IsASaveOfANewItem_UnderItsPage()
    {
        await _service.AddItemAsync(_zone, NewItem());

        Assert.That(_lifecycle.Runs.First().Operation,
            Is.EqualTo(new ContentOperation(ContentLifecycleAction.Save, "contentzoneitems", null, _page, ComponentKey: "ContentBlock", ParentNodeId: _zone)));
    }

    [Test]
    public async Task MoveItemAsync_IntoAnotherZone_NamesIt_AndWithinItsZoneDoesNot()
    {
        var other = Guid.NewGuid();
        await ZoneFixture.SeedAsync(_ctx, new ZoneAssignment { ContentZoneNodeId = other, ParentPageNodeId = _page, SlotName = "Side" });
        var item = await AddItemAsync();

        await _service.MoveItemAsync(item, _zone, 0);
        await _service.MoveItemAsync(item, other, 0);
        await _service.MoveItemAsync(Guid.NewGuid(), other, 0);

        Assert.That(_lifecycle.Runs.Where(r => r.Operation.Action == ContentLifecycleAction.Move).Select(r => r.Operation.ParentNodeId),
            Is.EqualTo(new Guid?[] { null, other, null }));
    }

    [Test]
    public async Task AddItemAsync_Denied_Throws_WithTheReason()
    {
        _lifecycle.DenyReason = Denied;

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => _service.AddItemAsync(_zone, NewItem()));

        Assert.That(ex!.Message, Is.EqualTo(Denied));
    }

    [Test]
    public async Task UpdateItemAsync_IsASaveOfTheItem_AndDeniedIsFalse()
    {
        var itemNodeId = await AddItemAsync();
        var item = (await _service.GetItemByNodeIdAsync(itemNodeId))!;
        _lifecycle.DenyReason = Denied;

        var updated = await _service.UpdateItemAsync(item with { ComponentPropertiesJson = "{\"a\":1}" });

        Assert.Multiple(() =>
        {
            Assert.That(updated, Is.False);
            Assert.That(Only(), Is.EqualTo(new ContentOperation(ContentLifecycleAction.Save, "contentzoneitems", itemNodeId, _page, ComponentKey: "ContentBlock")));
        });
    }

    [Test]
    public async Task RemoveItemAsync_IsASaveOfTheItem_AndDeniedIsFalse()
    {
        var itemNodeId = await AddItemAsync();
        _lifecycle.DenyReason = Denied;

        Assert.Multiple(async () =>
        {
            Assert.That(await _service.RemoveItemAsync(itemNodeId), Is.False);
            Assert.That(Only(), Is.EqualTo(new ContentOperation(ContentLifecycleAction.Save, "contentzoneitems", itemNodeId, _page)));
        });
    }

    [Test]
    public async Task ReorderItemsAsync_IsAReorderOfTheZonesItems_AndDeniedIsFalse()
    {
        var itemNodeId = await AddItemAsync();
        _lifecycle.DenyReason = Denied;

        Assert.Multiple(async () =>
        {
            Assert.That(await _service.ReorderItemsAsync(_zone, [itemNodeId]), Is.False);
            Assert.That(Only(), Is.EqualTo(new ContentOperation(ContentLifecycleAction.Reorder, "contentzoneitems", _zone, _page)));
        });
    }

    [Test]
    public async Task MoveItemAsync_IsAMoveOfTheItem_AndDeniedReturnsTheReason()
    {
        var itemNodeId = await AddItemAsync();
        _lifecycle.DenyReason = Denied;

        var result = await _service.MoveItemAsync(itemNodeId, _zone, 0);

        Assert.Multiple(() =>
        {
            Assert.That(result, Is.EqualTo((false, (string?)Denied)));
            Assert.That(Only(), Is.EqualTo(new ContentOperation(ContentLifecycleAction.Move, "contentzoneitems", itemNodeId, _page)));
        });
    }

    [Test]
    public async Task RestoreItemVersionAsync_IsARestoreOfTheVersionsItem_AndDeniedReturnsTheReason()
    {
        var itemNodeId = await AddItemAsync();
        var versionId = (await _service.GetItemByNodeIdAsync(itemNodeId))!.VersionId;
        _lifecycle.DenyReason = Denied;

        var result = await _service.RestoreItemVersionAsync(versionId, null, null);

        Assert.Multiple(() =>
        {
            Assert.That(result, Is.EqualTo((false, (string?)Denied)));
            Assert.That(Only(), Is.EqualTo(new ContentOperation(ContentLifecycleAction.Restore, "contentzoneitems", itemNodeId, _page)));
        });
    }

    [Test]
    public async Task RestoreItemVersionAsync_UnknownVersion_IsARestoreOfNoKnownItem()
    {
        await _service.RestoreItemVersionAsync(Guid.NewGuid(), null, null);

        Assert.That(Only(), Is.EqualTo(new ContentOperation(ContentLifecycleAction.Restore, "contentzoneitems")));
    }

    [Test]
    public async Task PublishPageZonesAsync_IsAPublishOfThePage_AndDeniedReportsTheReason()
    {
        _lifecycle.DenyReason = Denied;

        var all = await _service.PublishPageZonesAsync(_page);
        var some = await _service.PublishPageZoneItemsAsync(_page, [Guid.NewGuid()]);

        Assert.Multiple(() =>
        {
            Assert.That(all.Errors, Is.EqualTo(new[] { Denied }));
            Assert.That(some.Errors, Is.EqualTo(new[] { Denied }));
            Assert.That(_lifecycle.Runs.Select(r => r.Operation), Is.All.EqualTo(
                new ContentOperation(ContentLifecycleAction.Publish, "pages", _page)));
        });
    }

    [Test]
    public async Task PublishPageZonesAsync_UnknownRoot_IsNamedWithNoType()
    {
        var unknown = Guid.NewGuid();

        await _service.PublishPageZonesAsync(unknown);

        Assert.That(Only(), Is.EqualTo(new ContentOperation(ContentLifecycleAction.Publish, string.Empty, unknown)));
    }

    [Test]
    public async Task GetOrCreateByPageSlotAsync_CreatesTheZoneAsTheSystem()
    {
        await _service.GetOrCreateByPageSlotAsync(_page, "Side");

        var (operation, asSystem) = _lifecycle.Runs.Single();
        Assert.Multiple(() =>
        {
            Assert.That(asSystem, Is.True);
            Assert.That(operation.Action, Is.EqualTo(ContentLifecycleAction.Save));
            Assert.That(operation.ContentTypeKey, Is.EqualTo("contentzones"));
            Assert.That(operation.NodeId, Is.EqualTo(ZoneNodeIds.For(_page, "Side")));
            Assert.That(operation.RootNodeId, Is.EqualTo(_page));
        });
    }

    [Test]
    public async Task GetOrCreateByPageSlotAsync_Denied_Throws()
    {
        _lifecycle.DenyReason = Denied;

        await Assert.ThrowsAsync<InvalidOperationException>(() => _service.GetOrCreateByPageSlotAsync(_page, "Side"));
    }

    [Test]
    public async Task Deletes_AreDeletesOfTheirTarget_AndDeniedDeleteNothing()
    {
        var itemNodeId = await AddItemAsync();
        _lifecycle.DenyReason = Denied;

        var zoneDeleted = await _service.DeleteZoneAsync(_zone);
        var itemDeleted = await _service.DeleteItemAsync(itemNodeId);
        await Assert.ThrowsAsync<InvalidOperationException>(() => _service.DeletePageZonesAsync(_page));

        Assert.Multiple(() =>
        {
            Assert.That(zoneDeleted, Is.False);
            Assert.That(itemDeleted, Is.False);
            Assert.That(_lifecycle.Runs.Select(r => r.Operation), Is.EqualTo(new[]
            {
                new ContentOperation(ContentLifecycleAction.Delete, "contentzones", _zone, _page),
                new ContentOperation(ContentLifecycleAction.Delete, "contentzoneitems", itemNodeId, _page),
                new ContentOperation(ContentLifecycleAction.Delete, "pages", _page)
            }));
        });
    }

    [Test]
    public async Task PublishPageZonesAsync_ChecksEachWidgetItPublishes_AndARefusedOneIsNotPublished()
    {
        var itemNodeId = await AddItemAsync();
        (_lifecycle.DenyReason, _lifecycle.DenyType) = (Denied, "contentzoneitems");

        var refused = await _service.PublishPageZonesAsync(_page);
        var runs = _lifecycle.Runs.Select(r => r.Operation).ToList();
        _lifecycle.DenyReason = null;
        var published = await _service.PublishPageZoneItemsAsync(_page, [itemNodeId]);

        Assert.Multiple(() =>
        {
            Assert.That(refused.Errors, Is.EqualTo(new[] { Denied }));
            Assert.That(refused.FailedItemNodeIds, Is.EqualTo(new[] { itemNodeId }));
            Assert.That(runs, Is.EqualTo(new[]
            {
                new ContentOperation(ContentLifecycleAction.Publish, "pages", _page),
                new ContentOperation(ContentLifecycleAction.Publish, "contentzoneitems", itemNodeId, _page)
            }));
            Assert.That(published.Published.Select(i => i.Version.NodeId), Is.EqualTo(new[] { itemNodeId }), "it was still pending");
        });
    }

    /// <summary>Part of a page's delete, which the gate has allowed: a zone follows its page's rights.</summary>
    [Test]
    public async Task ReturnStrayItemsAsync_IsTheSystems_AndDeniedIsFalse()
    {
        var returned = await _service.ReturnStrayItemsAsync(_zone);
        _lifecycle.DenyReason = Denied;
        var refused = await _service.ReturnStrayItemsAsync(_zone);

        Assert.Multiple(() =>
        {
            Assert.That(returned, Is.True);
            Assert.That(refused, Is.False);
            Assert.That(_lifecycle.Runs, Is.All.EqualTo((new ContentOperation(ContentLifecycleAction.Delete, "contentzones", _zone, _page), true)));
        });
    }
}
