namespace WebWayCMS.Data.Services.Scheduling;

/// <summary>
/// Implemented by a schedule store that also serves tenant-scoped content (nodes with no site). Such content is
/// shared by every site, so the runner handles it in one tenant-level pass instead of once per site.
/// </summary>
public interface ITenantScheduleStore
{
    /// <summary>
    /// Up to <paramref name="take"/> schedules due at <paramref name="nowUtc"/> for tenant-scoped nodes only (nodes
    /// whose site is null), unpublishes first then publishes, each earliest first.
    /// </summary>
    Task<IReadOnlyList<ScheduledAction>> FindDueTenantAsync(DateTime nowUtc, int take, CancellationToken ct = default);
}
