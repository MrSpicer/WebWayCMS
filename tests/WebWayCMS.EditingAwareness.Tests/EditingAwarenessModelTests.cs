using Microsoft.Extensions.Options;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Editing;
using WebWayCMS.Data.Services.Lifecycle;
using WebWayCMS.Data.Services.Users;
using WebWayCMS.Models.Editing;

namespace WebWayCMS.Core.Tests.Editing;

[TestFixture]
public class EditingAwarenessModelTests
{
    private static readonly DateTime Now = new(2026, 12, 12, 10, 0, 0, DateTimeKind.Utc);
    private const string Me = "11111111-1111-1111-1111-111111111111";
    private const string Jane = "22222222-2222-2222-2222-222222222222";

    private IEditorPresenceStore _presence = null!;
    private IContentActivityStore _activity = null!;
    private IContentRootResolver _roots = null!;
    private IUserAdminService _users = null!;
    private EditingAwarenessOptions _options = null!;
    private EditingAwarenessModel _model = null!;

    [SetUp]
    public void SetUp()
    {
        _presence = Substitute.For<IEditorPresenceStore>();
        _activity = Substitute.For<IContentActivityStore>();
        _roots = Substitute.For<IContentRootResolver>();
        _users = Substitute.For<IUserAdminService>();
        _options = new EditingAwarenessOptions();
        _presence.BeatAsync(Arg.Any<EditorPresenceBeat>(), Arg.Any<CancellationToken>()).Returns(true);
        _presence.ListActiveAsync(Arg.Any<IReadOnlyCollection<Guid>?>(), Arg.Any<DateTime>(), Arg.Any<CancellationToken>())
            .Returns(Array.Empty<EditorPresenceDTO>());
        _activity.ListSinceAsync(default, default, default, default, default).ReturnsForAnyArgs(Array.Empty<ContentActivityDTO>());
        _roots.GetRootsAsync(default!, default, default).ReturnsForAnyArgs(Array.Empty<Guid>());
        _users.GetDisplayNamesAsync(default!, default).ReturnsForAnyArgs(new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            [Me] = "Me Myself",
            [Jane] = "Jane"
        });
        _model = new EditingAwarenessModel(_presence, _activity, _roots, _users, Options.Create(_options), new FixedTimeProvider(Now));
    }

    private static EditingBeatRequest Request(Guid session, Guid node, Guid? root = null, EditorScreen screen = EditorScreen.Form, long cursor = 5) => new()
    {
        SessionId = session,
        ContentType = "pages",
        NodeId = node,
        RootNodeId = root,
        Screen = screen,
        Cursor = cursor
    };

    private static EditorPresenceDTO Presence(Guid session, string user, Guid node, EditorScreen screen, int startedSecondsAgo, Guid? root = null) => new()
    {
        SessionId = session,
        UserId = user,
        NodeId = node,
        RootNodeId = root,
        ContentTypeKey = "pages",
        Screen = screen,
        StartedUtc = Now.AddSeconds(-startedSecondsAgo),
        LastSeenUtc = Now
    };

    private static ContentActivityDTO Activity(long id, string user, Guid node, ContentChangeKind kind, Guid? session = null) => new()
    {
        Id = id,
        NodeId = node,
        ContentTypeKey = "pages",
        Action = ContentLifecycleAction.Save,
        Kind = kind,
        UserId = user,
        EditorSessionId = session,
        Via = ContentActivitySource.Mcp,
        OccurredUtc = Now.AddMinutes(-2)
    };

    // ─── construction ────────────────────────────────────────────────────────

    [Test]
    public void Constructor_NullDependency_Throws()
    {
        var options = Options.Create(_options);
        var empty = Substitute.For<IOptions<EditingAwarenessOptions>>();
        empty.Value.Returns((EditingAwarenessOptions)null!);
        Assert.Multiple(() =>
        {
            Assert.That(() => new EditingAwarenessModel(null!, _activity, _roots, _users, options), Throws.ArgumentNullException);
            Assert.That(() => new EditingAwarenessModel(_presence, null!, _roots, _users, options), Throws.ArgumentNullException);
            Assert.That(() => new EditingAwarenessModel(_presence, _activity, null!, _users, options), Throws.ArgumentNullException);
            Assert.That(() => new EditingAwarenessModel(_presence, _activity, _roots, null!, options), Throws.ArgumentNullException);
            Assert.That(() => new EditingAwarenessModel(_presence, _activity, _roots, _users, null!), Throws.ArgumentNullException);
            Assert.That(() => new EditingAwarenessModel(_presence, _activity, _roots, _users, empty), Throws.ArgumentNullException);
        });
    }

    [Test]
    public void Options_AreExposed_AndDefaultClockWorks()
    {
        _options.Enabled = false;
        _options.HeartbeatSeconds = 20;
        var model = new EditingAwarenessModel(_presence, _activity, _roots, _users, Options.Create(_options));
        Assert.Multiple(() =>
        {
            Assert.That(model.Enabled, Is.False);
            Assert.That(model.HeartbeatSeconds, Is.EqualTo(20));
        });
    }

    [TestCase(ContentChangeKind.Created, true)]
    [TestCase(ContentChangeKind.Edited, true)]
    [TestCase(ContentChangeKind.Restored, true)]
    [TestCase(ContentChangeKind.PublishReverted, true)]
    [TestCase(ContentChangeKind.Deleted, true)]
    [TestCase(ContentChangeKind.RestoredFromBin, true)]
    [TestCase(ContentChangeKind.Purged, true)]
    [TestCase(ContentChangeKind.Redacted, true)]
    [TestCase(ContentChangeKind.Published, false)]
    [TestCase(ContentChangeKind.Unpublished, false)]
    [TestCase(ContentChangeKind.VersionDeleted, false)]
    public void IsStaleKind_ClassifiesEachKind(ContentChangeKind kind, bool stale) =>
        Assert.That(EditingAwarenessModel.IsStaleKind(kind), Is.EqualTo(stale));

    // ─── describe ────────────────────────────────────────────────────────────

    [Test]
    public void DescribeScreenAsync_BlankType_Throws() =>
        Assert.That(() => _model.DescribeScreenAsync(" ", Guid.NewGuid(), EditorScreen.Form), Throws.ArgumentException);

    [TestCase(EditorScreen.PageZones)]
    [TestCase(EditorScreen.LayoutZones)]
    public async Task DescribeScreenAsync_ZoneEditor_IsItsOwnRoot(EditorScreen screen)
    {
        var node = Guid.NewGuid();
        _activity.GetCursorAsync(Arg.Any<CancellationToken>()).Returns(42L);

        var described = await _model.DescribeScreenAsync("pages", node, screen);

        Assert.That(described, Is.EqualTo(new EditingScreen("pages", node, node, screen, 42)));
        await _roots.DidNotReceiveWithAnyArgs().GetRootsAsync(default!, default, default);
    }

    [Test]
    public async Task DescribeScreenAsync_Form_ResolvesTheRootAfterReadingTheCursor()
    {
        var item = Guid.NewGuid();
        var page = Guid.NewGuid();
        _roots.GetRootsAsync("contentzoneitems", item, Arg.Any<CancellationToken>()).Returns(new[] { page, Guid.NewGuid() });

        var form = await _model.DescribeScreenAsync("contentzoneitems", item, EditorScreen.Form);

        Assert.That(form.RootNodeId, Is.EqualTo(page));
        Received.InOrder(() =>
        {
            _activity.GetCursorAsync(Arg.Any<CancellationToken>());
            _roots.GetRootsAsync("contentzoneitems", item, Arg.Any<CancellationToken>());
        });
    }

    [Test]
    public async Task DescribeScreenAsync_NoRoot_IsNull()
    {
        var zone = await _model.DescribeScreenAsync("contentblocks", Guid.NewGuid(), EditorScreen.Zone);
        Assert.That(zone.RootNodeId, Is.Null);
    }

    // ─── heartbeat ───────────────────────────────────────────────────────────

    [Test]
    public void BeatAsync_BadArguments_Throw()
    {
        var valid = Request(Guid.NewGuid(), Guid.NewGuid());
        Assert.Multiple(() =>
        {
            Assert.That(() => _model.BeatAsync(" ", valid), Throws.ArgumentException);
            Assert.That(() => _model.BeatAsync(Me, null!), Throws.ArgumentNullException);
            Assert.That(() => _model.BeatAsync(Me, valid with { NodeId = Guid.Empty }), Throws.ArgumentException);
        });
    }

    [Test]
    public async Task BeatAsync_SessionOfAnotherUser_ReturnsNull()
    {
        _presence.BeatAsync(Arg.Any<EditorPresenceBeat>(), Arg.Any<CancellationToken>()).Returns(false);
        Assert.That(await _model.BeatAsync(Me, Request(Guid.NewGuid(), Guid.NewGuid())), Is.Null);
    }

    [Test]
    public async Task BeatAsync_RecordsTheBeat_NothingAround_KeepsCursor()
    {
        var session = Guid.NewGuid();
        var node = Guid.NewGuid();

        var status = await _model.BeatAsync(Me, Request(session, node, cursor: 7));

        Assert.Multiple(() =>
        {
            Assert.That(status!.Editors, Is.Empty);
            Assert.That(status.Changes, Is.Empty);
            Assert.That(status.Cursor, Is.EqualTo(7));
            Assert.That(status.ServerUtc, Is.EqualTo(Now));
        });
        await _presence.Received(1).BeatAsync(
            new EditorPresenceBeat(session, Me, node, null, "pages", EditorScreen.Form, Now), Arg.Any<CancellationToken>());
        await _presence.Received(1).ListActiveAsync(
            Arg.Is<IReadOnlyCollection<Guid>>(ids => ids.SequenceEqual(new[] { node })), Now.AddSeconds(-45), Arg.Any<CancellationToken>());
        await _activity.Received(1).ListSinceAsync(node, null, 7, EditingAwarenessModel.MaxChangesPerBeat, Arg.Any<CancellationToken>());
        await _users.DidNotReceiveWithAnyArgs().GetDisplayNamesAsync(default!, default);
    }

    [Test]
    public async Task BeatAsync_GroupsOthersPerUserAndScreen_LeavesOutThisPage()
    {
        var session = Guid.NewGuid();
        var page = Guid.NewGuid();
        var item = Guid.NewGuid();
        _presence.ListActiveAsync(Arg.Any<IReadOnlyCollection<Guid>?>(), Arg.Any<DateTime>(), Arg.Any<CancellationToken>())
            .Returns(new[]
            {
                Presence(session, Me, item, EditorScreen.Form, 300, page),
                Presence(Guid.NewGuid(), Jane.ToUpperInvariant(), page, EditorScreen.PageZones, 60),
                Presence(Guid.NewGuid(), Jane, page, EditorScreen.PageZones, 120),
                Presence(Guid.NewGuid(), Me, item, EditorScreen.Form, 30, page),
                Presence(Guid.NewGuid(), "gone", item, EditorScreen.Form, 10, page)
            });

        var status = await _model.BeatAsync(Me, Request(session, item, page));

        Assert.That(status!.Editors, Is.EqualTo(new[]
        {
            new EditingPresenceEntry("Jane", "PageZones", false, Now.AddSeconds(-120)),
            new EditingPresenceEntry("Me Myself", "Form", true, Now.AddSeconds(-30)),
            new EditingPresenceEntry(EditingAwarenessModel.UnknownUserName, "Form", false, Now.AddSeconds(-10))
        }));
        await _presence.Received(1).ListActiveAsync(
            Arg.Is<IReadOnlyCollection<Guid>>(ids => ids.SequenceEqual(new[] { item, page })), Arg.Any<DateTime>(), Arg.Any<CancellationToken>());
        // A form follows its own item only.
        await _activity.Received(1).ListSinceAsync(item, null, 5, Arg.Any<int>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task BeatAsync_ZoneEditor_FollowsTheTree_ReportsChangesButNotItsOwn()
    {
        var session = Guid.NewGuid();
        var page = Guid.NewGuid();
        var item = Guid.NewGuid();
        _activity.ListSinceAsync(page, page, 5, Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns(new[]
        {
            Activity(6, Jane, item, ContentChangeKind.Edited),
            Activity(7, Me, page, ContentChangeKind.Published, Guid.NewGuid()),
            Activity(9, Me, item, ContentChangeKind.Edited, session)
        });

        var status = await _model.BeatAsync(Me, Request(session, page, page, EditorScreen.PageZones));

        Assert.Multiple(() =>
        {
            Assert.That(status!.Cursor, Is.EqualTo(9));
            Assert.That(status.Changes, Is.EqualTo(new[]
            {
                new EditingChangeEntry(6, "Jane", false, "Mcp", "Save", "Edited", item, false, Now.AddMinutes(-2), true),
                new EditingChangeEntry(7, "Me Myself", true, "Mcp", "Save", "Published", page, true, Now.AddMinutes(-2), false)
            }));
        });
        // The root is its own item: the group is the page alone.
        await _presence.Received(1).ListActiveAsync(
            Arg.Is<IReadOnlyCollection<Guid>>(ids => ids.SequenceEqual(new[] { page })), Arg.Any<DateTime>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task BeatAsync_OnlyTheScreensOwnVariantsChanges_AreReported()
    {
        var session = Guid.NewGuid();
        var page = Guid.NewGuid();
        var item = Guid.NewGuid();
        _activity.ListSinceAsync(page, page, 5, Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns(new[]
        {
            Activity(6, Jane, item, ContentChangeKind.Edited) with { Culture = "fr" },
            Activity(7, Jane, page, ContentChangeKind.Edited) // default variant
        });

        var status = await _model.BeatAsync(
            Me, Request(session, page, page, EditorScreen.PageZones) with { Culture = "fr" });

        // The default variant's edit is another item's business for a French screen: left out, though it moves the cursor.
        Assert.Multiple(() =>
        {
            Assert.That(status!.Changes, Is.EqualTo(new[]
            {
                new EditingChangeEntry(6, "Jane", false, "Mcp", "Save", "Edited", item, false, Now.AddMinutes(-2), true, "fr")
            }));
            Assert.That(status.Cursor, Is.EqualTo(7));
        });
    }

    [Test]
    public async Task BeatAsync_WholeItemDelete_ReachesEveryVariant_ButAVariantDeleteOnlyItsOwn()
    {
        var session = Guid.NewGuid();
        var page = Guid.NewGuid();
        var item = Guid.NewGuid();
        _activity.ListSinceAsync(page, page, 5, Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns(new[]
        {
            Activity(6, Jane, page, ContentChangeKind.Deleted)
                with { Action = ContentLifecycleAction.Delete, Culture = "fr" },
            Activity(7, Jane, item, ContentChangeKind.Deleted)
                with { Action = ContentLifecycleAction.DeleteVariant, Culture = "fr" }
        });

        var status = await _model.BeatAsync(Me, Request(session, page, page, EditorScreen.PageZones));

        Assert.That(status!.Changes.Select(c => (c.Id, c.MakesStale)), Is.EqualTo(new[] { (6L, true) }));
    }

    // ─── leave and lists ─────────────────────────────────────────────────────

    [Test]
    public async Task LeaveAsync_ForgetsTheSession()
    {
        var session = Guid.NewGuid();
        Assert.That(() => _model.LeaveAsync(" ", session), Throws.ArgumentException);

        await _model.LeaveAsync(Me, session);

        await _presence.Received(1).LeaveAsync(session, Me, Arg.Any<CancellationToken>());
    }

    [Test]
    public void ListActiveForNodesAsync_BadArguments_Throw()
    {
        Assert.Multiple(() =>
        {
            Assert.That(() => _model.ListActiveForNodesAsync(" ", []), Throws.ArgumentException);
            Assert.That(() => _model.ListActiveForNodesAsync(Me, null!), Throws.ArgumentNullException);
        });
    }

    [Test]
    public async Task ListActiveForNodesAsync_NoUsableIds_ReturnsEmptyWithoutReading()
    {
        var result = await _model.ListActiveForNodesAsync(Me, [Guid.Empty]);

        Assert.That(result, Is.Empty);
        await _presence.DidNotReceiveWithAnyArgs().ListActiveAsync(default, default, default);
    }

    [Test]
    public async Task ListActiveForNodesAsync_MapsEditorsToTheirItemAndRoot_CapsTheIds()
    {
        var page = Guid.NewGuid();
        var item = Guid.NewGuid();
        var idle = Guid.NewGuid();
        _presence.ListActiveAsync(Arg.Any<IReadOnlyCollection<Guid>?>(), Arg.Any<DateTime>(), Arg.Any<CancellationToken>())
            .Returns(new[] { Presence(Guid.NewGuid(), Jane, item, EditorScreen.Form, 60, page) });
        var ids = new List<Guid> { page, item, idle, page };
        ids.AddRange(Enumerable.Range(0, 300).Select(_ => Guid.NewGuid()));

        var result = await _model.ListActiveForNodesAsync(Me, ids);

        Assert.Multiple(() =>
        {
            Assert.That(result.Keys, Is.EquivalentTo(new[] { page, item }));
            Assert.That(result[page].Single().Name, Is.EqualTo("Jane"));
            Assert.That(result[item].Single().Screen, Is.EqualTo("Form"));
        });
        await _presence.Received(1).ListActiveAsync(
            Arg.Is<IReadOnlyCollection<Guid>>(c => c.Count == EditingAwarenessModel.MaxListNodes),
            Now.AddSeconds(-45), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task ListActiveAsync_EveryOrOneItem()
    {
        var node = Guid.NewGuid();
        var row = Presence(Guid.NewGuid(), Jane, node, EditorScreen.Zone, 60, Guid.NewGuid());
        _presence.ListActiveAsync(null, Arg.Any<DateTime>(), Arg.Any<CancellationToken>()).Returns(new[] { row });

        var every = await _model.ListActiveAsync(null);
        var one = await _model.ListActiveAsync(node);

        Assert.Multiple(() =>
        {
            Assert.That(every, Is.EqualTo(new[]
            {
                new EditingSession(Jane, "Jane", "pages", node, row.RootNodeId, "Zone", row.StartedUtc, row.LastSeenUtc)
            }));
            Assert.That(one, Is.Empty);
        });
        await _presence.Received(1).ListActiveAsync(
            Arg.Is<IReadOnlyCollection<Guid>?>(ids => ids != null && ids.SequenceEqual(new[] { node })),
            Arg.Any<DateTime>(), Arg.Any<CancellationToken>());
    }
}
