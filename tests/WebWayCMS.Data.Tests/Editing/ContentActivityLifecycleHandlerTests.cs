using System.Security.Claims;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Editing;
using WebWayCMS.Data.Services.Lifecycle;

namespace WebWayCMS.Data.Tests.Editing;

[TestFixture]
public class ContentActivityLifecycleHandlerTests
{
    private static readonly DateTime At = new(2026, 12, 12, 10, 0, 0, DateTimeKind.Utc);
    private static readonly Guid User = Guid.NewGuid();
    private static readonly Guid Session = Guid.NewGuid();

    private IContentActivityStore _store = null!;
    private IContentRootResolver _roots = null!;
    private IEditorSessionContext _session = null!;
    private ContentActivityLifecycleHandler _handler = null!;
    private List<ContentActivityDTO> _appended = null!;

    [SetUp]
    public void SetUp()
    {
        _store = Substitute.For<IContentActivityStore>();
        _roots = Substitute.For<IContentRootResolver>();
        _session = Substitute.For<IEditorSessionContext>();
        _session.EditorSessionId.Returns(Session);
        _session.Via.Returns(ContentActivitySource.Mcp);
        _roots.GetRootsAsync(Arg.Any<string>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(Array.Empty<Guid>());
        _appended = [];
        _store.AppendAsync(Arg.Do<IReadOnlyCollection<ContentActivityDTO>>(rows => _appended.AddRange(rows)), Arg.Any<CancellationToken>())
            .Returns(Task.CompletedTask);
        _handler = new ContentActivityLifecycleHandler(_store, _roots, _session);
    }

    private static ContentLifecycleEvent Event(ContentActor actor, Guid? requestRoot, params ContentChange[] changes) =>
        new(new ContentLifecycleRequest(ContentLifecycleAction.Publish, "pages", Guid.NewGuid(), requestRoot, actor), changes, At);

    private static ContentActor UserActor() => new(User, new ClaimsPrincipal(), false);

    private static ContentChange Change(Guid node, string type = "contentzoneitems", ContentChangeKind kind = ContentChangeKind.Published) =>
        new(node, type, Guid.NewGuid(), Guid.Empty, kind);

    [Test]
    public void Constructor_NullDependency_Throws()
    {
        Assert.Multiple(() =>
        {
            Assert.That(() => new ContentActivityLifecycleHandler(null!, _roots, _session), Throws.ArgumentNullException);
            Assert.That(() => new ContentActivityLifecycleHandler(_store, null!, _session), Throws.ArgumentNullException);
            Assert.That(() => new ContentActivityLifecycleHandler(_store, _roots, null!), Throws.ArgumentNullException);
        });
    }

    [Test]
    public void HandleAsync_Null_Throws() =>
        Assert.That(() => _handler.HandleAsync(null!), Throws.ArgumentNullException);

    [Test]
    public async Task HandleAsync_SystemOrAnonymous_RecordsNothing()
    {
        await _handler.HandleAsync(Event(ContentActor.System, null, Change(Guid.NewGuid())));
        await _handler.HandleAsync(Event(ContentActor.Anonymous, null, Change(Guid.NewGuid())));

        await _store.DidNotReceiveWithAnyArgs().AppendAsync(default!, default);
    }

    [Test]
    public async Task HandleAsync_RowPerChangeAndRoot_WithActorSessionAndChannel()
    {
        var page = Guid.NewGuid();
        var other = Guid.NewGuid();
        var item = Guid.NewGuid();
        var shared = Guid.NewGuid();
        var route = Guid.NewGuid();
        var requestRoot = Guid.NewGuid();
        _roots.GetRootsAsync("contentzoneitems", item, Arg.Any<CancellationToken>()).Returns(new[] { page });
        _roots.GetRootsAsync("contentzoneitems", shared, Arg.Any<CancellationToken>()).Returns(new[] { page, other });

        await _handler.HandleAsync(Event(UserActor(), requestRoot,
            Change(item, kind: ContentChangeKind.Edited), Change(shared), Change(route, "routes")));

        Assert.Multiple(() =>
        {
            Assert.That(_appended.Select(r => (r.NodeId, r.RootNodeId)), Is.EqualTo(new (Guid, Guid?)[]
            {
                (item, page), (shared, page), (shared, other), (route, requestRoot)
            }));
            var first = _appended[0];
            Assert.That(first.ContentTypeKey, Is.EqualTo("contentzoneitems"));
            Assert.That(first.Action, Is.EqualTo(ContentLifecycleAction.Publish));
            Assert.That(first.Kind, Is.EqualTo(ContentChangeKind.Edited));
            Assert.That(first.UserId, Is.EqualTo(User.ToString()));
            Assert.That(first.EditorSessionId, Is.EqualTo(Session));
            Assert.That(first.Via, Is.EqualTo(ContentActivitySource.Mcp));
            Assert.That(first.OccurredUtc, Is.EqualTo(At));
        });
    }
}
