using Microsoft.EntityFrameworkCore;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Editing;
using WebWayCMS.Data.Services.Lifecycle;
using WebWayCMS.EditingAwareness.PersonalData;

namespace WebWayCMS.Data.Tests.Editing;

[TestFixture]
public class EditingAwarenessPersonalDataTests
{
    private static readonly DateTime T0 = new(2026, 12, 12, 10, 0, 0, DateTimeKind.Utc);

    private string _db = null!;
    private CmsDbContext _ctx = null!;

    [SetUp]
    public void SetUp()
    {
        _db = TestContexts.NewDb();
        _ctx = TestContexts.Cms(_db);
    }

    [TearDown]
    public void TearDown() => _ctx.Dispose();

    private static ContentActivityDTO Activity(string userId, int minutes = 0) => new()
    {
        NodeId = Guid.NewGuid(),
        ContentTypeKey = "pages",
        Action = ContentLifecycleAction.Save,
        Kind = ContentChangeKind.Edited,
        UserId = userId,
        Via = ContentActivitySource.Admin,
        OccurredUtc = T0.AddMinutes(minutes),
    };

    private static EditorPresenceDTO Presence(Guid session, string userId, int seconds = 0) => new()
    {
        SessionId = session,
        UserId = userId,
        NodeId = Guid.NewGuid(),
        ContentTypeKey = "pages",
        Screen = EditorScreen.Form,
        StartedUtc = T0.AddSeconds(seconds),
        LastSeenUtc = T0.AddSeconds(seconds),
    };

    [Test]
    public void Contributor_Constructor_NullArguments_Throw()
    {
        var presence = Substitute.For<IEditorPresenceStore>();
        var activity = Substitute.For<IContentActivityStore>();
        Assert.Multiple(() =>
        {
            Assert.That(() => new EditingAwarenessPersonalDataContributor(null!, activity), Throws.ArgumentNullException);
            Assert.That(() => new EditingAwarenessPersonalDataContributor(presence, null!), Throws.ArgumentNullException);
        });
    }

    [Test]
    public async Task Contributor_ExportsAndErasesPresenceAndActivity()
    {
        var presence = Substitute.For<IEditorPresenceStore>();
        var activity = Substitute.For<IContentActivityStore>();
        var presences = new[] { Presence(Guid.NewGuid(), "u1") };
        var activities = new[] { Activity("u1") };
        presence.ListForUserAsync("u1", Arg.Any<CancellationToken>()).Returns(presences);
        activity.ListForUserAsync("u1", Arg.Any<CancellationToken>()).Returns(activities);
        var contributor = new EditingAwarenessPersonalDataContributor(presence, activity);

        var export = await contributor.ExportAsync("u1");
        await contributor.EraseAsync("u1");
        await presence.Received(1).DeleteForUserAsync("u1", Arg.Any<CancellationToken>());
        await activity.Received(1).DeleteForUserAsync("u1", Arg.Any<CancellationToken>());

        Assert.Multiple(() =>
        {
            Assert.That(contributor.SectionName, Is.EqualTo("EditingAwareness"));
            Assert.That(contributor.Store, Is.EqualTo(WebWayCMS.PersonalData.PersonalDataStore.Tenant));
            Assert.That(export, Is.Not.Null);
        });
    }

    [Test]
    public async Task ContentActivityStore_ListsAndDeletesAUsersRows()
    {
        var store = new EfContentActivityStore(_ctx);
        await store.AppendAsync([Activity("u1", 1), Activity("u2", 2), Activity("u1", 3)]);

        var rows = await store.ListForUserAsync("u1");
        var removed = await store.DeleteForUserAsync("u1");
        var removedAgain = await store.DeleteForUserAsync("u1");
        var other = await store.ListForUserAsync("u2");

        Assert.Multiple(() =>
        {
            Assert.That(rows, Has.Count.EqualTo(2));
            Assert.That(rows[0].OccurredUtc, Is.EqualTo(T0.AddMinutes(3)));
            Assert.That(removed, Is.EqualTo(2));
            Assert.That(removedAgain, Is.Zero);
            Assert.That(other, Has.Count.EqualTo(1));
        });
    }

    [Test]
    public void ContentActivityStore_DeleteForUser_NullUser_Throws()
    {
        Assert.That(() => new EfContentActivityStore(_ctx).DeleteForUserAsync(null!), Throws.ArgumentNullException);
    }

    [Test]
    public async Task EditorPresenceStore_ListsAndDeletesAUsersRows()
    {
        var store = new EfEditorPresenceStore(_ctx);
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        await store.BeatAsync(new EditorPresenceBeat(first, "u1", Guid.NewGuid(), null, "pages", EditorScreen.Form, T0));
        await store.BeatAsync(new EditorPresenceBeat(second, "u1", Guid.NewGuid(), null, "pages", EditorScreen.Form, T0.AddSeconds(5)));
        await store.BeatAsync(new EditorPresenceBeat(Guid.NewGuid(), "u2", Guid.NewGuid(), null, "pages", EditorScreen.Form, T0));

        var rows = await store.ListForUserAsync("u1");
        var removed = await store.DeleteForUserAsync("u1");
        var removedAgain = await store.DeleteForUserAsync("u1");
        var other = await store.ListForUserAsync("u2");

        Assert.Multiple(() =>
        {
            Assert.That(rows, Has.Count.EqualTo(2));
            Assert.That(rows[0].SessionId, Is.EqualTo(first));
            Assert.That(removed, Is.EqualTo(2));
            Assert.That(removedAgain, Is.Zero);
            Assert.That(other, Has.Count.EqualTo(1));
        });
    }

    [Test]
    public void EditorPresenceStore_DeleteForUser_NullUser_Throws()
    {
        Assert.That(() => new EfEditorPresenceStore(_ctx).DeleteForUserAsync(null!), Throws.ArgumentNullException);
    }

    [Test]
    public async Task Contributor_Sites_AreThoseOfTheItemsTheUserEdited()
    {
        var (opened, edited, purged) = (Presence(Guid.NewGuid(), "u1"), Activity("u1"), Activity("u1"));
        var (siteA, siteB) = (Guid.NewGuid(), Guid.NewGuid());
        _ctx.Set<ContentNode>().AddRange(
            new ContentNode { Id = opened.NodeId, ContentTypeKey = "pages", SiteId = siteA },
            new ContentNode { Id = edited.NodeId, ContentTypeKey = "pages", SiteId = siteB },
            new ContentNode { Id = Guid.NewGuid(), ContentTypeKey = "pages", SiteId = Guid.NewGuid() });
        await _ctx.SaveChangesAsync();
        var presence = Substitute.For<IEditorPresenceStore>();
        var activity = Substitute.For<IContentActivityStore>();
        presence.ListForUserAsync("u1", Arg.Any<CancellationToken>()).Returns([opened]);
        activity.ListForUserAsync("u1", Arg.Any<CancellationToken>()).Returns([edited, purged]);

        Assert.Multiple(async () =>
        {
            Assert.That(await new EditingAwarenessPersonalDataContributor(presence, activity, _ctx).SitesAsync("u1"),
                Is.EquivalentTo(new Guid?[] { siteA, siteB }));
            Assert.That(await new EditingAwarenessPersonalDataContributor(presence, activity).SitesAsync("u1"), Is.Empty);
        });
    }
}
