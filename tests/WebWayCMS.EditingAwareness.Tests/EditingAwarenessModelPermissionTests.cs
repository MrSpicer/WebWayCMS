using Microsoft.Extensions.Options;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Editing;
using WebWayCMS.Data.Services.Permissions;
using WebWayCMS.Data.Services.Users;
using WebWayCMS.Models.Editing;

namespace WebWayCMS.Core.Tests.Editing;

/// <summary>Presence is shown only for items the user may view.</summary>
[TestFixture]
public class EditingAwarenessModelPermissionTests
{
    private static readonly DateTime Now = new(2026, 12, 12, 10, 0, 0, DateTimeKind.Utc);
    private const string Me = "11111111-1111-1111-1111-111111111111";
    private static readonly Guid Visible = Guid.NewGuid();
    private static readonly Guid Unseen = Guid.NewGuid();

    private IEditorPresenceStore _presence = null!;
    private EditingAwarenessModel _model = null!;

    [SetUp]
    public void SetUp()
    {
        _presence = Substitute.For<IEditorPresenceStore>();
        _presence.BeatAsync(Arg.Any<EditorPresenceBeat>(), Arg.Any<CancellationToken>()).Returns(true);
        _presence.ListActiveAsync(Arg.Any<IReadOnlyCollection<Guid>?>(), Arg.Any<DateTime>(), Arg.Any<CancellationToken>())
            .Returns(_ => new[] { Row(Visible), Row(Unseen) });
        var activity = Substitute.For<IContentActivityStore>();
        activity.ListSinceAsync(default, default, default, default, default).ReturnsForAnyArgs(Array.Empty<ContentActivityDTO>());
        var roots = Substitute.For<IContentRootResolver>();
        roots.GetRootsAsync(default!, default, default).ReturnsForAnyArgs(Array.Empty<Guid>());
        var users = Substitute.For<IUserAdminService>();
        users.GetDisplayNamesAsync(default!, default).ReturnsForAnyArgs(new Dictionary<string, string>());
        var filters = Substitute.For<IContentPermissionFilters>();
        filters.AllowedAsync(ContentPermissions.View, Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(call => call.Arg<IReadOnlyCollection<Guid>>().Where(id => id == Visible).ToHashSet());
        _model = new EditingAwarenessModel(_presence, activity, roots, users, Options.Create(new EditingAwarenessOptions()),
            new FixedTimeProvider(Now), filters);
    }

    private static EditorPresenceDTO Row(Guid node) => new()
    {
        SessionId = Guid.NewGuid(),
        UserId = "someone",
        NodeId = node,
        ContentTypeKey = "pages",
        Screen = EditorScreen.Form,
        StartedUtc = Now,
        LastSeenUtc = Now
    };

    private static EditingBeatRequest Beat(Guid node) => new()
    {
        SessionId = Guid.NewGuid(),
        ContentType = "pages",
        NodeId = node,
        Screen = EditorScreen.Form,
        Cursor = 0
    };

    [Test]
    public async Task BeatAsync_OnAnItemTheUserMayNotView_RecordsNothing()
    {
        Assert.That(await _model.BeatAsync(Me, Beat(Unseen)), Is.Null);
        await _presence.DidNotReceiveWithAnyArgs().BeatAsync(default!, default);
        Assert.That(await _model.BeatAsync(Me, Beat(Visible)), Is.Not.Null);
    }

    [Test]
    public async Task Lists_ShowOnlyItemsTheUserMayView()
    {
        var forNodes = await _model.ListActiveForNodesAsync(Me, [Visible, Unseen]);
        var none = await _model.ListActiveForNodesAsync(Me, [Unseen]);
        var all = await _model.ListActiveAsync(null);

        Assert.Multiple(() =>
        {
            Assert.That(forNodes.Keys, Is.EqualTo(new[] { Visible }));
            Assert.That(none, Is.Empty);
            Assert.That(all.Select(s => s.NodeId), Is.EqualTo(new[] { Visible }));
        });
    }
}
