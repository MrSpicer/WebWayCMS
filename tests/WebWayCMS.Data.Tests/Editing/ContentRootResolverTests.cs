using Microsoft.EntityFrameworkCore;

using NUnit.Framework;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.Editing;

namespace WebWayCMS.Data.Tests.Editing;

[TestFixture]
public class ContentRootResolverTests
{
    private readonly Guid _page = Guid.NewGuid();
    private readonly Guid _mainZone = Guid.NewGuid();
    private readonly Guid _container = Guid.NewGuid();
    private readonly Guid _columnZone = Guid.NewGuid();
    private readonly Guid _item = Guid.NewGuid();
    private readonly Guid _nested = Guid.NewGuid();
    private readonly Guid _unplaced = Guid.NewGuid();
    private readonly Guid _layout = Guid.NewGuid();

    private CmsDbContext _ctx = null!;
    private ContentRootResolver _resolver = null!;

    [SetUp]
    public async Task SetUp()
    {
        _ctx = TestContexts.Cms(TestContexts.NewDb());
        // Page → Main zone → container item → its Left zone → nested item; plus an item in Main and an unplaced one.
        await ZoneFixture.SeedAsync(_ctx,
            new ZoneAssignment { ContentZoneNodeId = _mainZone, SlotName = "Main", ParentPageNodeId = _page },
            new ZoneAssignment { ContentZoneNodeId = _columnZone, SlotName = "Left", ParentItemNodeId = _container });
        var container = await _ctx.Set<ContentVersion>().FirstAsync(v => v.NodeId == _container);
        _ctx.Set<ContentRelation>().Add(new ContentRelation
        {
            Id = Guid.NewGuid(),
            SourceVersionId = container.Id,
            TargetNodeId = _mainZone,
            Name = ZoneRelations.Zone,
            Ordinal = 0,
            Kind = RelationKind.Containment
        });
        _ctx.Set<ContentZoneItemDTO>().AddRange(Item(_item, _mainZone), Item(_nested, _columnZone), Item(_unplaced, null));
        _ctx.Set<PageLayoutDTO>().Add(Layout(_layout));
        await _ctx.SaveChangesAsync();
        _ctx.ChangeTracker.Clear();
        _resolver = new ContentRootResolver(new PageZoneTree(_ctx));
    }

    [TearDown]
    public void TearDown() => _ctx.Dispose();

    private static ContentVersion Version(Guid nodeId, string type) => new()
    {
        Id = Guid.NewGuid(),
        NodeId = nodeId,
        Node = new ContentNode { Id = nodeId, ContentTypeKey = type },
        State = ContentVersionState.Draft,
        IsCurrentDraft = true,
        Title = type
    };

    private static ContentZoneItemDTO Item(Guid nodeId, Guid? zone)
    {
        var version = Version(nodeId, ZoneRelations.ItemContentType);
        if (zone is { } zoneId)
            ZoneFixture.Place(version, zoneId, 1);
        return new ContentZoneItemDTO { VersionId = version.Id, ComponentName = "RichText", Version = version };
    }

    private static PageLayoutDTO Layout(Guid nodeId)
    {
        var version = Version(nodeId, "pagelayouts");
        return new PageLayoutDTO { VersionId = version.Id, ViewName = "_Layout", Version = version };
    }

    [Test]
    public void Constructor_NullTree_Throws() =>
        Assert.That(() => new ContentRootResolver(null!), Throws.ArgumentNullException);

    [Test]
    public async Task GetRootsAsync_ResolvesEachKind()
    {
        var page = await _resolver.GetRootsAsync("pages", _page);
        var layout = await _resolver.GetRootsAsync("pagelayouts", _layout);
        var item = await _resolver.GetRootsAsync(ZoneRelations.ItemContentType, _item);
        var nested = await _resolver.GetRootsAsync("ContentZoneItems", _nested);
        var zone = await _resolver.GetRootsAsync("contentzones", _columnZone);
        var unplaced = await _resolver.GetRootsAsync(ZoneRelations.ItemContentType, _unplaced);
        var missing = await _resolver.GetRootsAsync(ZoneRelations.ItemContentType, Guid.NewGuid());
        var other = await _resolver.GetRootsAsync("contentblocks", Guid.NewGuid());

        Assert.Multiple(() =>
        {
            Assert.That(page, Is.EqualTo(new[] { _page }));
            Assert.That(layout, Is.EqualTo(new[] { _layout }));
            Assert.That(item, Is.EqualTo(new[] { _page }));
            Assert.That(nested, Is.EqualTo(new[] { _page }));
            Assert.That(zone, Is.EqualTo(new[] { _page }));
            Assert.That(unplaced, Is.Empty);
            Assert.That(missing, Is.Empty);
            Assert.That(other, Is.Empty);
        });
    }
}
