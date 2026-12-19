using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Hooks;

namespace WebWayCMS.Data.Services.Scheduling;

/// <summary>
/// Scheduling's say in a publish (see <see cref="ContentScheduleQueries"/>): a version waiting on its start goes live
/// at that time, not now, and one whose end already passed would go live with nothing left to take it down.
/// </summary>
public sealed class ScheduledPublishRule : IContentPublishRule
{
    /// <summary>A publish refused because the version's scheduled end (<see cref="ContentVersion.PublishEndUtc"/>) has passed.</summary>
    public const string ExpiredEndDateMessage = "The publication end date has passed: clear it or set a later date, then publish.";

    public Task<ContentPublishRefusal?> CheckAsync(ContentVersion draft, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(draft);
        var now = DateTime.UtcNow;
        if (ContentScheduleQueries.IsPendingStart(draft, now))
            return Task.FromResult<ContentPublishRefusal?>(
                new(ContentScheduleQueries.ScheduledPublishMessage(draft.PublishStartUtc!.Value), IsDeferred: true));
        return Task.FromResult(draft.PublishEndUtc <= now ? new ContentPublishRefusal(ExpiredEndDateMessage) : null);
    }
}
