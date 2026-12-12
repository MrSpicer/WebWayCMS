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
}
