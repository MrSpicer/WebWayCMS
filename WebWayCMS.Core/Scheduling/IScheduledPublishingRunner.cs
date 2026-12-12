namespace WebWayCMS.Scheduling;

/// <summary>Carries out the schedules that are due (see <c>ContentScheduleQueries</c> for the rule).</summary>
public interface IScheduledPublishingRunner
{
    /// <summary>Publishes and unpublishes everything due now; returns how many succeeded.</summary>
    Task<int> RunOnceAsync(CancellationToken ct = default);
}
