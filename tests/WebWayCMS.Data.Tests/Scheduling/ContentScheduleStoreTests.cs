using NUnit.Framework;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Scheduling;
using WebWayCMS.Data.Services.Variants;

namespace WebWayCMS.Data.Tests.Scheduling;

[TestFixture]
public class ContentScheduleStoreTests
{
    private static readonly DateTime Now = new(2026, 12, 12, 12, 0, 0, DateTimeKind.Utc);

    private string _db = null!;

    [SetUp]
    public void SetUp() => _db = TestContexts.NewDb();

    private ContentScheduleStore NewStore() => new(TestContexts.Cms(_db));

    /// <summary>Writes one node with the given versions (numbered from 0 in order).</summary>
    private Guid AddNode(params ContentVersion[] versions) => AddNode("articles", Guid.Empty, false, versions);

    private Guid AddNode(string type, Guid siteId, bool deleted, params ContentVersion[] versions)
    {
        using var ctx = TestContexts.Cms(_db);
        var node = new ContentNode { Id = Guid.NewGuid(), ContentTypeKey = type, SiteId = siteId, IsDeleted = deleted };
        ctx.Add(node);
        for (var i = 0; i < versions.Length; i++)
            ctx.Add(versions[i] with { Id = versions[i].Id == Guid.Empty ? Guid.NewGuid() : versions[i].Id, NodeId = node.Id, Node = node, VersionNumber = i });
        ctx.SaveChanges();
        return node.Id;
    }

    /// <summary>A current draft saved at <paramref name="created"/> with a start of <paramref name="start"/>.</summary>
    private static ContentVersion Draft(DateTime created, DateTime? start, Guid? by = null, Guid? id = null)
        => new() { Id = id ?? Guid.Empty, State = ContentVersionState.Draft, IsCurrentDraft = true, CreatedUtc = created, PublishStartUtc = start, CreatedBy = by };

    /// <summary>A live version published at <paramref name="published"/> with an end of <paramref name="end"/>.</summary>
    private static ContentVersion Live(DateTime published, DateTime? end, bool currentDraft = true, Guid? by = null, Guid? id = null)
        => new() { Id = id ?? Guid.Empty, State = ContentVersionState.Published, IsCurrentDraft = currentDraft, CreatedUtc = published.AddMinutes(-1), PublishedUtc = published, PublishEndUtc = end, CreatedBy = by };

    private static ContentVersion Archived(DateTime created, DateTime? start = null, DateTime? end = null, Guid? by = null)
        => new() { State = ContentVersionState.Archived, CreatedUtc = created, PublishStartUtc = start, PublishEndUtc = end, CreatedBy = by };

    // ─── FindDueAsync ─────────────────────────────────────────────────────────

    [Test]
    public void Ctor_NullContext_Throws()
        => Assert.That(() => new ContentScheduleStore(null!), Throws.ArgumentNullException);

    [Test]
    public async Task FindDueAsync_DraftWhoseFutureStartArrived_IsDuePublish()
    {
        var nodeId = AddNode(Draft(Now.AddHours(-2), Now.AddMinutes(-1)));

        var due = await NewStore().FindDueAsync(Now, 10);

        Assert.That(due, Has.Count.EqualTo(1));
        Assert.That(due[0], Is.EqualTo(new ScheduledAction(ScheduledActionKind.Publish, nodeId, "articles", due[0].VersionId, Now.AddMinutes(-1))));
    }

    [Test]
    public async Task FindDueAsync_IgnoresStartsThatAreNotSchedules()
    {
        AddNode(Draft(Now.AddHours(-2), Now.AddHours(1)));                                   // still ahead
        AddNode(Draft(Now.AddHours(-2), Now.AddHours(-3)));                                  // back-dated (before the save)
        AddNode(Draft(Now.AddHours(-2), null));                                              // no date
        AddNode(Draft(Now.AddHours(-2), Now.AddMinutes(-1)) with { PublishedUtc = Now.AddMinutes(-30) }); // published once, then taken down
        AddNode(Draft(Now.AddHours(-2), Now.AddMinutes(-1)) with { IsCurrentDraft = false }); // not the current draft
        AddNode("articles", Guid.Empty, deleted: true, Draft(Now.AddHours(-2), Now.AddMinutes(-1)));

        Assert.That(await NewStore().FindDueAsync(Now, 10), Is.Empty);
    }

    [Test]
    public async Task FindDueAsync_NonDefaultVariantStart_IsDue()
    {
        var nodeId = AddNode(Draft(Now.AddHours(-2), Now.AddMinutes(-1)) with { Culture = "fr" });

        var due = await NewStore().FindDueAsync(Now, 10);

        Assert.Multiple(() =>
        {
            Assert.That(due.Single().NodeId, Is.EqualTo(nodeId));
            Assert.That(due.Single().Culture, Is.EqualTo("fr"));
        });
    }

    [Test]
    public async Task FindDueAsync_LiveVersionWhoseEndArrived_IsDueUnpublish()
    {
        var nodeId = AddNode(Live(Now.AddHours(-2), Now.AddMinutes(-1)));

        var due = await NewStore().FindDueAsync(Now, 10);

        Assert.That(due.Single().Kind, Is.EqualTo(ScheduledActionKind.Unpublish));
        Assert.That(due.Single().NodeId, Is.EqualTo(nodeId));
        Assert.That(due.Single().DueUtc, Is.EqualTo(Now.AddMinutes(-1)));
    }

    [Test]
    public async Task FindDueAsync_IgnoresEndsThatAreNotSchedules()
    {
        AddNode(Live(Now.AddHours(-2), Now.AddHours(1)));                                       // still ahead
        AddNode(Live(Now.AddHours(-2), Now.AddHours(-3)));                                      // ended before it went live
        AddNode(Live(Now.AddHours(-2), null));                                                  // no date
        AddNode(Archived(Now.AddHours(-3), end: Now.AddMinutes(-1)), Draft(Now.AddHours(-2), null)); // not live
        AddNode("articles", Guid.Empty, deleted: true, Live(Now.AddHours(-2), Now.AddMinutes(-1)));

        Assert.That(await NewStore().FindDueAsync(Now, 10), Is.Empty);
    }

    [Test]
    public async Task FindDueAsync_LiveVersionWithNoPublishStamp_CountsItsEnd()
    {
        AddNode(Live(Now.AddHours(-2), Now.AddMinutes(-1)) with { PublishedUtc = null });

        Assert.That(await NewStore().FindDueAsync(Now, 10), Has.Count.EqualTo(1));
    }

    [Test]
    public async Task FindDueAsync_UnpublishesFirst_EachEarliestFirst_UpToTake()
    {
        var lateStart = AddNode(Draft(Now.AddHours(-2), Now.AddMinutes(-1)));
        var earlyStart = AddNode(Draft(Now.AddHours(-2), Now.AddMinutes(-5)));
        var lateEnd = AddNode(Live(Now.AddHours(-2), Now.AddMinutes(-2)));
        var earlyEnd = AddNode(Live(Now.AddHours(-2), Now.AddMinutes(-9)));

        var all = await NewStore().FindDueAsync(Now, 10);
        var three = await NewStore().FindDueAsync(Now, 3);
        var two = await NewStore().FindDueAsync(Now, 2);
        var none = await NewStore().FindDueAsync(Now, 0);

        Assert.Multiple(() =>
        {
            Assert.That(all.Select(a => a.NodeId), Is.EqualTo(new[] { earlyEnd, lateEnd, earlyStart, lateStart }));
            Assert.That(three.Select(a => a.NodeId), Is.EqualTo(new[] { earlyEnd, lateEnd, earlyStart }));
            Assert.That(two.Select(a => a.NodeId), Is.EqualTo(new[] { earlyEnd, lateEnd }));
            Assert.That(none, Is.Empty);
        });
    }

    [Test]
    public async Task FindDueAsync_ReadsOnlyTheCurrentSite()
    {
        var site = Guid.NewGuid();
        var mine = AddNode("articles", site, false, Draft(Now.AddHours(-2), Now.AddMinutes(-1)));
        AddNode("articles", Guid.NewGuid(), false, Draft(Now.AddHours(-2), Now.AddMinutes(-1)));

        var due = await new ContentScheduleStore(SiteContexts.Cms(_db, site)).FindDueAsync(Now, 10);

        Assert.That(due.Select(a => a.NodeId), Is.EqualTo(new[] { mine }));
    }

    // ─── FindSchedulerUserIdAsync ─────────────────────────────────────────────

    private static ScheduledAction Action(ScheduledActionKind kind, Guid versionId)
        => new(kind, Guid.Empty, "articles", versionId, Now);

    [Test]
    public void FindSchedulerUserIdAsync_NullAction_Throws()
        => Assert.That(() => NewStore().FindSchedulerUserIdAsync(null!), Throws.ArgumentNullException);

    [Test]
    public async Task FindSchedulerUserIdAsync_UnknownVersion_IsNull()
        => Assert.That(await NewStore().FindSchedulerUserIdAsync(Action(ScheduledActionKind.Publish, Guid.NewGuid())), Is.Null);

    [Test]
    public async Task FindSchedulerUserIdAsync_Start_IsWhoeverFirstSavedTheDate_InTheUnbrokenRun()
    {
        Guid admin = Guid.NewGuid(), editor = Guid.NewGuid(), earlier = Guid.NewGuid();
        var start = Now.AddHours(1);
        var draft = Guid.NewGuid();
        AddNode(
            Archived(Now.AddHours(-5), start, by: earlier),          // same date, but the run is broken below
            Archived(Now.AddHours(-4), null, by: earlier),
            Archived(Now.AddHours(-3), start, by: admin),            // set the date
            Archived(Now.AddHours(-2), start, by: editor),           // kept it
            Draft(Now.AddHours(-1), start, by: editor, id: draft));  // kept it

        Assert.That(await NewStore().FindSchedulerUserIdAsync(Action(ScheduledActionKind.Publish, draft)), Is.EqualTo(admin));
    }

    [Test]
    public async Task FindSchedulerUserIdAsync_End_WalksBackFromTheLiveVersion_AndIgnoresNewerDrafts()
    {
        Guid admin = Guid.NewGuid(), editor = Guid.NewGuid();
        var end = Now.AddHours(1);
        var live = Guid.NewGuid();
        AddNode(
            Archived(Now.AddHours(-3), end: Now, by: editor),
            Archived(Now.AddHours(-2), end: end, by: admin),
            Live(Now.AddHours(-1), end, currentDraft: false, by: editor, id: live),
            Draft(Now.AddMinutes(-10), null, by: editor) with { PublishEndUtc = end });

        Assert.That(await NewStore().FindSchedulerUserIdAsync(Action(ScheduledActionKind.Unpublish, live)), Is.EqualTo(admin));
    }

    [Test]
    public async Task FindSchedulerUserIdAsync_DateSetByTheSystem_IsNull()
    {
        var draft = Guid.NewGuid();
        AddNode(Draft(Now.AddHours(-1), Now.AddHours(1), by: null, id: draft));

        Assert.That(await NewStore().FindSchedulerUserIdAsync(Action(ScheduledActionKind.Publish, draft)), Is.Null);
    }

    // ─── GetPendingAsync ──────────────────────────────────────────────────────

    [Test]
    public async Task GetPendingAsync_ListsSchedulesStillAhead_MergingAStartAndAnEndOfOneItem()
    {
        var starting = AddNode(Draft(Now.AddHours(-2), Now.AddHours(1)));
        var ending = AddNode(Live(Now.AddHours(-2), Now.AddHours(2)));
        var both = AddNode(Live(Now.AddHours(-3), Now.AddHours(4), currentDraft: false), Draft(Now.AddHours(-2), Now.AddHours(3)));
        AddNode(Draft(Now.AddHours(-2), Now.AddMinutes(-1)));   // due, not pending
        AddNode(Draft(Now.AddHours(-2), Now.AddHours(-3)));     // back-dated

        var pending = await NewStore().GetPendingAsync(Now, ContentVariant.Default);

        Assert.That(pending, Is.EquivalentTo(new Dictionary<Guid, ContentSchedule>
        {
            [starting] = new(Now.AddHours(1), null),
            [ending] = new(null, Now.AddHours(2)),
            [both] = new(Now.AddHours(3), Now.AddHours(4)),
        }));
    }

    [Test]
    public async Task GetPendingAsync_IsPerVariant_SoOneVariantDoesNotOverwriteAnother()
    {
        var nodeId = AddNode(
            Draft(Now.AddHours(-2), Now.AddHours(1)),
            Draft(Now.AddHours(-2), Now.AddHours(5)) with { Culture = "fr" });

        var @default = await NewStore().GetPendingAsync(Now, ContentVariant.Default);
        var fr = await NewStore().GetPendingAsync(Now, new ContentVariant("fr", string.Empty));

        Assert.Multiple(() =>
        {
            Assert.That(@default[nodeId].PublishUtc, Is.EqualTo(Now.AddHours(1)));
            Assert.That(fr[nodeId].PublishUtc, Is.EqualTo(Now.AddHours(5)));
        });
    }
}
