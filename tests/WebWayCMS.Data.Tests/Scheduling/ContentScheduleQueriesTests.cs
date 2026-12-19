using NUnit.Framework;

using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Scheduling;

namespace WebWayCMS.Data.Tests.Scheduling;

[TestFixture]
public class ContentScheduleQueriesTests
{
    private static readonly DateTime Now = new(2026, 12, 12, 12, 0, 0, DateTimeKind.Utc);

    private static ContentVersion Waiting() => new()
    {
        IsCurrentDraft = true, State = ContentVersionState.Draft, CreatedUtc = Now.AddHours(-1), PublishStartUtc = Now.AddHours(1)
    };

    [Test]
    public void IsPendingStart_NullVersion_Throws()
        => Assert.That(() => ContentScheduleQueries.IsPendingStart(null!, Now), Throws.ArgumentNullException);

    [Test]
    public void IsPendingStart_ACurrentDraftWithAFutureStartSavedBeforeIt_IsPending()
        => Assert.That(ContentScheduleQueries.IsPendingStart(Waiting(), Now), Is.True);

    [Test]
    public void IsPendingStart_AnyConditionMissing_IsNotPending()
        => Assert.Multiple(() =>
        {
            Assert.That(ContentScheduleQueries.IsPendingStart(Waiting() with { IsCurrentDraft = false }, Now), Is.False);
            Assert.That(ContentScheduleQueries.IsPendingStart(Waiting() with { State = ContentVersionState.Published }, Now), Is.False);
            Assert.That(ContentScheduleQueries.IsPendingStart(Waiting() with { PublishedUtc = Now.AddDays(-1) }, Now), Is.False);
            Assert.That(ContentScheduleQueries.IsPendingStart(Waiting() with { PublishStartUtc = null }, Now), Is.False);
            Assert.That(ContentScheduleQueries.IsPendingStart(Waiting() with { CreatedUtc = Now.AddHours(2) }, Now), Is.False);
            Assert.That(ContentScheduleQueries.IsPendingStart(Waiting(), Now.AddHours(1)), Is.False);
        });

    [Test]
    public void ScheduledPublishMessage_NamesTheUtcTime()
        => Assert.That(ContentScheduleQueries.ScheduledPublishMessage(Now.AddMinutes(5)),
            Is.EqualTo("Scheduled: goes live at 2026-12-12 12:05 UTC."));

    [Test]
    public void Queries_SplitTheSchedulesAroundNow()
    {
        static ContentVersion Start(DateTime start) => new()
        {
            Id = Guid.NewGuid(), Node = new ContentNode(), IsCurrentDraft = true, State = ContentVersionState.Draft,
            CreatedUtc = Now.AddHours(-3), PublishStartUtc = start,
        };
        static ContentVersion End(DateTime end) => new()
        {
            Id = Guid.NewGuid(), Node = new ContentNode(), State = ContentVersionState.Published,
            PublishedUtc = Now.AddHours(-3), PublishEndUtc = end,
        };
        ContentVersion dueStart = Start(Now), pendingStart = Start(Now.AddHours(1)), dueEnd = End(Now), pendingEnd = End(Now.AddHours(1));
        var versions = new[] { dueStart, pendingStart, dueEnd, pendingEnd, Start(Now.AddHours(-4)), End(Now.AddHours(-4)) }.AsQueryable();

        Assert.Multiple(() =>
        {
            Assert.That(versions.DueStarts(Now), Is.EqualTo(new[] { dueStart }));
            Assert.That(versions.PendingStarts(Now), Is.EqualTo(new[] { pendingStart }));
            Assert.That(versions.DueEnds(Now), Is.EqualTo(new[] { dueEnd }));
            Assert.That(versions.PendingEnds(Now), Is.EqualTo(new[] { pendingEnd }));
        });
    }
}
