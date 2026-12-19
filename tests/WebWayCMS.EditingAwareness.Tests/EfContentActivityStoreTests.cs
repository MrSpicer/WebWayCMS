using NUnit.Framework;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Editing;
using WebWayCMS.Data.Services.Lifecycle;

namespace WebWayCMS.Data.Tests.Editing;

[TestFixture]
public class EfContentActivityStoreTests
{
    private static readonly DateTime T0 = new(2026, 12, 12, 10, 0, 0, DateTimeKind.Utc);
    private static readonly Guid Node = Guid.NewGuid();
    private static readonly Guid Root = Guid.NewGuid();

    private CmsDbContext _ctx = null!;
    private EfContentActivityStore _store = null!;

    [SetUp]
    public void SetUp()
    {
        _ctx = TestContexts.Cms(TestContexts.NewDb());
        _store = new EfContentActivityStore(_ctx);
    }

    [TearDown]
    public void TearDown() => _ctx.Dispose();

    private static ContentActivityDTO Row(Guid node, Guid? root = null, int minutes = 0) => new()
    {
        NodeId = node,
        RootNodeId = root,
        ContentTypeKey = "contentzoneitems",
        Action = ContentLifecycleAction.Save,
        Kind = ContentChangeKind.Edited,
        UserId = "u1",
        Via = ContentActivitySource.Admin,
        OccurredUtc = T0.AddMinutes(minutes)
    };

    [Test]
    public void Constructor_NullContext_Throws() =>
        Assert.That(() => new EfContentActivityStore(null!), Throws.ArgumentNullException);

    [Test]
    public void AppendAsync_Null_Throws() =>
        Assert.That(() => _store.AppendAsync(null!), Throws.ArgumentNullException);

    [Test]
    public async Task AppendAsync_Empty_WritesNothing()
    {
        await _store.AppendAsync([]);
        Assert.That(await _store.GetCursorAsync(), Is.Zero);
    }

    [Test]
    public async Task AppendAsync_AssignsAscendingIds_CursorIsNewest()
    {
        await _store.AppendAsync([Row(Node), Row(Node)]);
        var rows = await _store.ListSinceAsync(Node, null, 0, 10);

        var cursor = await _store.GetCursorAsync();
        Assert.Multiple(() =>
        {
            Assert.That(rows, Has.Count.EqualTo(2));
            Assert.That(rows[1].Id, Is.GreaterThan(rows[0].Id));
            Assert.That(cursor, Is.EqualTo(rows[1].Id));
            Assert.That(_ctx.ChangeTracker.Entries().Any(), Is.False);
        });
    }

    [Test]
    public async Task ListSinceAsync_ItemOnly_LeavesOutTreeAndEarlierRows()
    {
        await _store.AppendAsync([Row(Node)]);
        var cursor = await _store.GetCursorAsync();
        await _store.AppendAsync([Row(Node, Root), Row(Guid.NewGuid(), Root), Row(Root, Root)]);

        var rows = await _store.ListSinceAsync(Node, null, cursor, 10);

        Assert.That(rows.Select(r => r.NodeId), Is.EqualTo(new[] { Node }));
    }

    [Test]
    public async Task ListSinceAsync_WithRoot_IncludesTheRootAndItsTree()
    {
        var other = Guid.NewGuid();
        var inTree = Guid.NewGuid();
        await _store.AppendAsync([Row(Node), Row(inTree, Root), Row(Root), Row(other)]);

        var rows = await _store.ListSinceAsync(Node, Root, 0, 10);

        Assert.That(rows.Select(r => r.NodeId), Is.EqualTo(new[] { Node, inTree, Root }));
    }

    [Test]
    public async Task ListSinceAsync_Take_LimitsOldestFirst()
    {
        await _store.AppendAsync([Row(Node, minutes: 1), Row(Node, minutes: 2), Row(Node, minutes: 3)]);

        var rows = await _store.ListSinceAsync(Node, null, 0, 2);

        Assert.That(rows.Select(r => r.OccurredUtc), Is.EqualTo(new[] { T0.AddMinutes(1), T0.AddMinutes(2) }));
    }

    [Test]
    public async Task ListSinceAsync_NoTake_ReturnsNothing()
    {
        await _store.AppendAsync([Row(Node)]);
        Assert.That(await _store.ListSinceAsync(Node, null, 0, 0), Is.Empty);
    }

    [Test]
    public async Task PruneAsync_RemovesRowsBefore()
    {
        await _store.AppendAsync([Row(Node, minutes: -120), Row(Node, minutes: -90), Row(Node)]);

        var removed = await _store.PruneAsync(T0.AddMinutes(-30));

        var left = await _store.ListSinceAsync(Node, null, 0, 10);
        Assert.Multiple(() =>
        {
            Assert.That(removed, Is.EqualTo(2));
            Assert.That(left, Has.Count.EqualTo(1));
        });
    }
}
