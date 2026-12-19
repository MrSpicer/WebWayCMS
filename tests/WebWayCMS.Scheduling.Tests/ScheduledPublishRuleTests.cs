using NUnit.Framework;

using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Hooks;
using WebWayCMS.Data.Services.Scheduling;

namespace WebWayCMS.Data.Tests.Scheduling;

[TestFixture]
public class ScheduledPublishRuleTests
{
    private static ContentVersion Draft(DateTime? start = null, DateTime? end = null)
        => new() { IsCurrentDraft = true, State = ContentVersionState.Draft, CreatedUtc = DateTime.UtcNow.AddMinutes(-5), PublishStartUtc = start, PublishEndUtc = end };

    [Test]
    public void CheckAsync_Null_Throws()
        => Assert.That(() => new ScheduledPublishRule().CheckAsync(null!), Throws.ArgumentNullException);

    [Test]
    public async Task CheckAsync_WaitingOnItsStart_IsDeferred_EvenWithAPastEnd()
    {
        var start = DateTime.UtcNow.AddHours(1);

        var answer = await new ScheduledPublishRule().CheckAsync(Draft(start, DateTime.UtcNow.AddHours(-1)));

        Assert.That(answer, Is.EqualTo(new ContentPublishRefusal(ContentScheduleQueries.ScheduledPublishMessage(start), IsDeferred: true)));
    }

    [Test]
    public async Task CheckAsync_EndPassed_IsRefused_NotDeferred()
        => Assert.That(await new ScheduledPublishRule().CheckAsync(Draft(end: DateTime.UtcNow.AddMinutes(-1))),
            Is.EqualTo(new ContentPublishRefusal(ScheduledPublishRule.ExpiredEndDateMessage)));

    [Test]
    public async Task CheckAsync_NoDatesOrEndAhead_Allows()
    {
        Assert.That(await new ScheduledPublishRule().CheckAsync(Draft()), Is.Null);
        Assert.That(await new ScheduledPublishRule().CheckAsync(Draft(end: DateTime.UtcNow.AddHours(1))), Is.Null);
    }
}
