using Microsoft.EntityFrameworkCore;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.Caching;
using WebWayCMS.Data.Services.PageSets;
using WebWayCMS.Data.Services.Permissions;

namespace WebWayCMS.Data.Tests;

/// <summary>
/// The zone service's <c>GetItemsAsync</c>/<c>GetZoneByNameAsync</c> read through
/// <see cref="IContentReadCache"/> in Published mode only — like the store.
/// </summary>
[TestFixture]
public class ContentZoneServiceReadCacheTests
{
    private string _db = null!;
    private FakeContentReadCache _cache = null!;

    [SetUp]
    public void SetUp()
    {
        _db = TestContexts.NewDb();
        _cache = new FakeContentReadCache();
    }

    private ContentZoneService NewService(ContentReadMode mode = ContentReadMode.Published, IContentReadCache? readCache = null,
        bool inTransaction = false, IContentPermissionFilters? readFilters = null)
    {
        var context = inTransaction ? TestContexts.CmsInTransaction(_db) : TestContexts.Cms(_db);
        var rc = new TestReadContext(mode);
        var scope = new ChangeSetScope(context, new DefaultContentUserContext());
        var zoneStore = new ContentStore<ContentZoneDTO>(context, rc, scope, new DefaultContentUserContext(), "contentzones");
        var itemStore = new ContentStore<ContentZoneItemDTO>(context, rc, scope, new DefaultContentUserContext(), "contentzoneitems");
        return new ContentZoneService(context, zoneStore, itemStore, rc, scope, Substitute.For<ICMSRouteService>(),
            new PageZoneTree(context), Substitute.For<IPageSetRecorder>(), readCache, readFilters: readFilters);
    }

    private static ContentZoneDTO PublishedZone(string name)
    {
        var nodeId = Guid.NewGuid();
        var versionId = Guid.NewGuid();
        return new ContentZoneDTO
        {
            VersionId = versionId,
            Name = name,
            Version = new ContentVersion
            {
                Id = versionId,
                NodeId = nodeId,
                Node = new ContentNode { Id = nodeId, ContentTypeKey = "contentzones" },
                State = ContentVersionState.Published,
                IsCurrentDraft = true,
                Title = name,
            },
        };
    }

    private static ContentZoneItemDTO PublishedItem(ContentVersion zoneVersion, int ordinal)
    {
        var nodeId = Guid.NewGuid();
        var versionId = Guid.NewGuid();
        var item = new ContentZoneItemDTO
        {
            VersionId = versionId,
            IsActive = true,
            ComponentName = "ContentBlock",
            Version = new ContentVersion
            {
                Id = versionId,
                NodeId = nodeId,
                Node = new ContentNode { Id = nodeId, ContentTypeKey = "contentzoneitems" },
                State = ContentVersionState.Published,
                IsCurrentDraft = true,
                Title = "ContentBlock",
            },
        };
        ZoneFixture.Place(item.Version, zoneVersion.NodeId, ordinal);
        return item;
    }

    private async Task<ContentZoneDTO> SeedZoneAsync(string name, int items = 1)
    {
        var zone = PublishedZone(name);
        using var context = TestContexts.Cms(_db);
        context.AddRange(zone, zone.Version, zone.Version.Node!);
        for (var i = 0; i < items; i++)
            context.AddRange(PublishedItem(zone.Version, i));
        await context.SaveChangesAsync();
        return zone;
    }

    [Test]
    public async Task GetItemsAsync_Published_CachesAfterFirstCall()
    {
        var zone = await SeedZoneAsync("Main");

        var first = await NewService(readCache: _cache).GetItemsAsync(zone.Version.NodeId);
        var second = await NewService(readCache: _cache).GetItemsAsync(zone.Version.NodeId);

        Assert.Multiple(() =>
        {
            Assert.That(first, Has.Count.EqualTo(1));
            Assert.That(second, Has.Count.EqualTo(1));
            Assert.That(_cache.FactoryCalls, Is.EqualTo(1));
            Assert.That(_cache.Keys.Single(), Does.StartWith("zonesvc:items:"));
        });
    }

    [Test]
    public async Task GetItemsAsync_OnThePublicSite_ShowsTheWidgetsTheVisitorMayView_AfterTheCache()
    {
        var zone = await SeedZoneAsync("Main", items: 2);
        var filters = Substitute.For<IContentPermissionFilters>();
        filters.VisibleAsync("contentzoneitems", Arg.Any<IReadOnlyList<ContentZoneItemDTO>>(), Arg.Any<CancellationToken>())
            .Returns(c => c.Arg<IReadOnlyList<ContentZoneItemDTO>>().Take(1).ToList());

        var offSite = await NewService(readCache: _cache, readFilters: filters).GetItemsAsync(zone.Version.NodeId);
        filters.IsPublic.Returns(true);
        var onSite = await NewService(readCache: _cache, readFilters: filters).GetItemsAsync(zone.Version.NodeId);

        Assert.Multiple(() =>
        {
            Assert.That(offSite, Has.Count.EqualTo(2));
            Assert.That(onSite, Has.Count.EqualTo(1));
            Assert.That(_cache.FactoryCalls, Is.EqualTo(1), "the cache keeps every item");
        });
    }

    [Test]
    public async Task Reads_DraftMode_NeverTouchTheCache()
    {
        var zone = await SeedZoneAsync("Main");

        var first = await NewService(ContentReadMode.Draft, _cache).GetItemsAsync(zone.Version.NodeId);
        var second = await NewService(ContentReadMode.Draft, _cache).GetItemsAsync(zone.Version.NodeId);

        Assert.Multiple(() =>
        {
            Assert.That(first, Has.Count.EqualTo(1));
            Assert.That(second, Has.Count.EqualTo(1));
            Assert.That(_cache.FactoryCalls, Is.Zero, "Draft reads go straight to the database");
        });
    }

    [Test]
    public async Task Reads_NullCache_NeverCache()
    {
        var zone = await SeedZoneAsync("Main");

        _ = await NewService(readCache: null).GetItemsAsync(zone.Version.NodeId);
        _ = await NewService().GetItemsAsync(zone.Version.NodeId);

        Assert.That(_cache.FactoryCalls, Is.Zero);
    }

    [Test]
    public async Task Reads_InOpenTransaction_BypassTheCache()
    {
        // An in-transaction read may see uncommitted writes and must see its own: never from (or into) the cache.
        var zone = await SeedZoneAsync("Main");
        var service = NewService(readCache: _cache, inTransaction: true);

        var items = await service.GetItemsAsync(zone.Version.NodeId);
        var again = await service.GetItemsAsync(zone.Version.NodeId);

        Assert.Multiple(() =>
        {
            Assert.That(items, Has.Count.EqualTo(1));
            Assert.That(again, Has.Count.EqualTo(1));
            Assert.That(_cache.FactoryCalls, Is.Zero);
        });
    }

    [Test]
    public async Task Reads_PassTheCallersToken()
    {
        var zone = await SeedZoneAsync("Main");
        using var cts = new CancellationTokenSource();
        var service = NewService(readCache: _cache);

        _ = await service.GetItemsAsync(zone.Version.NodeId, cts.Token);

        Assert.That(_cache.Tokens, Has.Count.EqualTo(1).And.All.EqualTo(cts.Token));
    }

    [Test]
    public async Task GetItemsAsync_InAnAdminRead_ShowsTheWidgetsTheUserMayView()
    {
        var zone = await SeedZoneAsync("Main", items: 2);
        var filters = Substitute.For<IContentPermissionFilters>();
        filters.IsActive.Returns(true);
        filters.VisibleAsync("contentzoneitems", Arg.Any<IReadOnlyList<ContentZoneItemDTO>>(), Arg.Any<CancellationToken>())
            .Returns(c => c.Arg<IReadOnlyList<ContentZoneItemDTO>>().Take(1).ToList());

        Assert.That(await NewService(readFilters: filters).GetItemsAsync(zone.Version.NodeId), Has.Count.EqualTo(1));
        await filters.Received(1).VisibleAsync("contentzoneitems", Arg.Any<IReadOnlyList<ContentZoneItemDTO>>(), Arg.Any<CancellationToken>());
    }
}
