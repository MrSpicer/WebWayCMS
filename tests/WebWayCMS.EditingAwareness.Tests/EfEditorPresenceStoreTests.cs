using Microsoft.EntityFrameworkCore;

using NUnit.Framework;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Editing;

namespace WebWayCMS.Data.Tests.Editing;

[TestFixture]
public class EfEditorPresenceStoreTests
{
    private static readonly DateTime T0 = new(2026, 12, 12, 10, 0, 0, DateTimeKind.Utc);

    private string _db = null!;
    private CmsDbContext _ctx = null!;
    private EfEditorPresenceStore _store = null!;

    [SetUp]
    public void SetUp()
    {
        _db = TestContexts.NewDb();
        _ctx = TestContexts.Cms(_db);
        _store = new EfEditorPresenceStore(_ctx);
    }

    [TearDown]
    public void TearDown() => _ctx.Dispose();

    private static EditorPresenceBeat Beat(
        Guid session, string user = "u1", Guid? node = null, Guid? root = null,
        EditorScreen screen = EditorScreen.Form, int seconds = 0) =>
        new(session, user, node ?? NodeA, root, "contentblocks", screen, T0.AddSeconds(seconds));

    private static readonly Guid NodeA = Guid.NewGuid();
    private static readonly Guid NodeB = Guid.NewGuid();
    private static readonly Guid Root = Guid.NewGuid();

    private async Task<EditorPresenceDTO?> RowAsync(Guid session)
    {
        await using var read = TestContexts.Cms(_db);
        return await read.Set<EditorPresenceDTO>().FirstOrDefaultAsync(p => p.SessionId == session);
    }

    [Test]
    public void Constructor_NullContext_Throws() =>
        Assert.That(() => new EfEditorPresenceStore(null!), Throws.ArgumentNullException);

    [Test]
    public void BeatAsync_Null_Throws() =>
        Assert.That(() => _store.BeatAsync(null!), Throws.ArgumentNullException);

    [Test]
    public async Task BeatAsync_NewSession_InsertsRow()
    {
        var session = Guid.NewGuid();
        Assert.That(await _store.BeatAsync(Beat(session, root: Root, screen: EditorScreen.PageZones)), Is.True);

        var row = await RowAsync(session);
        Assert.Multiple(() =>
        {
            Assert.That(row!.UserId, Is.EqualTo("u1"));
            Assert.That(row.NodeId, Is.EqualTo(NodeA));
            Assert.That(row.RootNodeId, Is.EqualTo(Root));
            Assert.That(row.ContentTypeKey, Is.EqualTo("contentblocks"));
            Assert.That(row.Screen, Is.EqualTo(EditorScreen.PageZones));
            Assert.That(row.StartedUtc, Is.EqualTo(T0));
            Assert.That(row.LastSeenUtc, Is.EqualTo(T0));
            Assert.That(_ctx.ChangeTracker.Entries().Any(), Is.False);
        });
    }

    [Test]
    public async Task BeatAsync_SameItem_KeepsStartMovesLastSeen()
    {
        var session = Guid.NewGuid();
        await _store.BeatAsync(Beat(session));
        await _store.BeatAsync(Beat(session, seconds: 15));

        var row = await RowAsync(session);
        Assert.Multiple(() =>
        {
            Assert.That(row!.StartedUtc, Is.EqualTo(T0));
            Assert.That(row.LastSeenUtc, Is.EqualTo(T0.AddSeconds(15)));
        });
    }

    [Test]
    public async Task BeatAsync_OtherItem_RestartsPresence()
    {
        var session = Guid.NewGuid();
        await _store.BeatAsync(Beat(session));
        await _store.BeatAsync(Beat(session, node: NodeB, seconds: 15));

        var row = await RowAsync(session);
        Assert.Multiple(() =>
        {
            Assert.That(row!.NodeId, Is.EqualTo(NodeB));
            Assert.That(row.StartedUtc, Is.EqualTo(T0.AddSeconds(15)));
        });
    }

    [Test]
    public async Task BeatAsync_OtherScreenSameItem_RestartsPresence()
    {
        var session = Guid.NewGuid();
        await _store.BeatAsync(Beat(session));
        await _store.BeatAsync(Beat(session, screen: EditorScreen.Zone, seconds: 15));

        var row = await RowAsync(session);
        Assert.Multiple(() =>
        {
            Assert.That(row!.Screen, Is.EqualTo(EditorScreen.Zone));
            Assert.That(row.StartedUtc, Is.EqualTo(T0.AddSeconds(15)));
        });
    }

    [Test]
    public async Task BeatAsync_SessionOfAnotherUser_RefusedUnchanged()
    {
        var session = Guid.NewGuid();
        await _store.BeatAsync(Beat(session));

        Assert.That(await _store.BeatAsync(Beat(session, user: "u2", node: NodeB, seconds: 15)), Is.False);
        var row = await RowAsync(session);
        Assert.Multiple(() =>
        {
            Assert.That(row!.UserId, Is.EqualTo("u1"));
            Assert.That(row.NodeId, Is.EqualTo(NodeA));
        });
    }

    [Test]
    public async Task BeatAsync_InsertLosesRace_RetriesAsUpdate()
    {
        var session = Guid.NewGuid();
        var interceptor = new FailFirstSaveInterceptor(async () =>
        {
            await using var winner = TestContexts.Cms(_db);
            await new EfEditorPresenceStore(winner).BeatAsync(Beat(session));
        });
        await using var racing = TestContexts.Cms(_db, interceptor);

        var result = await new EfEditorPresenceStore(racing).BeatAsync(Beat(session, seconds: 5));

        var row = await RowAsync(session);
        Assert.Multiple(() =>
        {
            Assert.That(result, Is.True);
            Assert.That(row!.StartedUtc, Is.EqualTo(T0));
            Assert.That(row.LastSeenUtc, Is.EqualTo(T0.AddSeconds(5)));
        });
    }

    [Test]
    public void LeaveAsync_NullUser_Throws() =>
        Assert.That(() => _store.LeaveAsync(Guid.NewGuid(), null!), Throws.ArgumentNullException);

    [Test]
    public async Task LeaveAsync_OwnSession_RemovesIt_OtherUsersKept()
    {
        var mine = Guid.NewGuid();
        var theirs = Guid.NewGuid();
        await _store.BeatAsync(Beat(mine));
        await _store.BeatAsync(Beat(theirs, user: "u2"));

        await _store.LeaveAsync(mine, "u1");
        await _store.LeaveAsync(theirs, "u1");
        await _store.LeaveAsync(Guid.NewGuid(), "u1");

        var mineRow = await RowAsync(mine);
        var theirRow = await RowAsync(theirs);
        Assert.Multiple(() =>
        {
            Assert.That(mineRow, Is.Null);
            Assert.That(theirRow, Is.Not.Null);
        });
    }

    [Test]
    public async Task ListActiveAsync_FiltersByItemOrRootAndLastSeen()
    {
        var onItem = Guid.NewGuid();
        var onRoot = Guid.NewGuid();
        var inTree = Guid.NewGuid();
        var expired = Guid.NewGuid();
        var elsewhere = Guid.NewGuid();
        await _store.BeatAsync(Beat(onItem, seconds: 30));
        await _store.BeatAsync(Beat(onRoot, node: Root, screen: EditorScreen.PageZones, seconds: 20));
        await _store.BeatAsync(Beat(inTree, node: NodeB, root: Root, seconds: 10));
        await _store.BeatAsync(Beat(expired, seconds: -60));
        await _store.BeatAsync(Beat(elsewhere, node: Guid.NewGuid(), seconds: 30));

        var active = await _store.ListActiveAsync([NodeA, Root], T0);

        Assert.That(active.Select(p => p.SessionId), Is.EqualTo(new[] { inTree, onRoot, onItem }));
    }

    [Test]
    public async Task ListActiveAsync_NoIds_ReturnsEveryLiveSession()
    {
        await _store.BeatAsync(Beat(Guid.NewGuid()));
        await _store.BeatAsync(Beat(Guid.NewGuid(), node: NodeB));
        await _store.BeatAsync(Beat(Guid.NewGuid(), seconds: -60));

        Assert.That(await _store.ListActiveAsync(null, T0), Has.Count.EqualTo(2));
    }

    [Test]
    public async Task ListActiveAsync_EmptyIds_ReturnsNothing()
    {
        await _store.BeatAsync(Beat(Guid.NewGuid()));
        Assert.That(await _store.ListActiveAsync([], T0), Is.Empty);
    }

    [Test]
    public async Task PruneAsync_RemovesRowsLastSeenBefore()
    {
        var old1 = Guid.NewGuid();
        var old2 = Guid.NewGuid();
        var live = Guid.NewGuid();
        await _store.BeatAsync(Beat(old1, seconds: -120));
        await _store.BeatAsync(Beat(old2, seconds: -90));
        await _store.BeatAsync(Beat(live));

        var removed = await _store.PruneAsync(T0.AddSeconds(-30));

        var liveRow = await RowAsync(live);
        var oldRow = await RowAsync(old1);
        Assert.Multiple(() =>
        {
            Assert.That(removed, Is.EqualTo(2));
            Assert.That(liveRow, Is.Not.Null);
            Assert.That(oldRow, Is.Null);
        });
    }

    [Test]
    public async Task ListActiveAsync_InASite_ListsOnlyThatSitesItems()
    {
        var (siteA, siteB) = (Guid.NewGuid(), Guid.NewGuid());
        var (mine, theirs) = (Guid.NewGuid(), Guid.NewGuid());
        _ctx.AddRange(
            new ContentNode { Id = mine, ContentTypeKey = "pages", SiteId = siteA },
            new ContentNode { Id = theirs, ContentTypeKey = "pages", SiteId = siteB });
        await _ctx.SaveChangesAsync();
        await _store.BeatAsync(Beat(Guid.NewGuid(), node: mine));
        await _store.BeatAsync(Beat(Guid.NewGuid(), node: theirs));

        await using var scoped = SiteContexts.Cms(_db, siteA);
        var active = await new EfEditorPresenceStore(scoped).ListActiveAsync(null, T0.AddMinutes(-1));

        Assert.That(active.Select(p => p.NodeId), Is.EqualTo(new[] { mine }));
    }

    [Test]
    public async Task ListActiveAsync_SkipsEditorsOfAnItemOrRootInTheBin()
    {
        var (binned, live) = (Guid.NewGuid(), Guid.NewGuid());
        _ctx.Set<ContentNode>().AddRange(
            new ContentNode { Id = binned, ContentTypeKey = "pages", IsDeleted = true },
            new ContentNode { Id = live, ContentTypeKey = "pages" });
        await _ctx.SaveChangesAsync();
        var shown = Guid.NewGuid();
        await _store.BeatAsync(Beat(Guid.NewGuid(), node: binned));
        await _store.BeatAsync(Beat(Guid.NewGuid(), node: live, root: binned));
        await _store.BeatAsync(Beat(shown, node: live));

        Assert.That((await _store.ListActiveAsync(null, T0)).Select(p => p.SessionId), Is.EqualTo(new[] { shown }));
    }
}
