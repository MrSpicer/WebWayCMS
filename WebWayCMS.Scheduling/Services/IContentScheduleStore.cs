using WebWayCMS.Data.Services.Variants;

namespace WebWayCMS.Data.Services.Scheduling;

/// <summary>Reads the schedules (see <see cref="ContentScheduleQueries"/> for the rule) of the current site's content.</summary>
public interface IContentScheduleStore
{
    /// <summary>
    /// Up to <paramref name="take"/> schedules due at <paramref name="nowUtc"/>: the unpublishes first, then the
    /// publishes, each earliest first. Content every site shares is left out (<see cref="ITenantScheduleStore"/>).
    /// </summary>
    Task<IReadOnlyList<ScheduledAction>> FindDueAsync(DateTime nowUtc, int take, CancellationToken ct = default);

    /// <summary>
    /// Who set <paramref name="action"/>'s date: the creator of the oldest version in the unbroken run, back from the
    /// scheduled version, of versions carrying the same date. Null when that version was written by the system (or
    /// the scheduled version is gone).
    /// </summary>
    Task<Guid?> FindSchedulerUserIdAsync(ScheduledAction action, CancellationToken ct = default);

    /// <summary>
    /// Every item in <paramref name="variant"/> with a schedule still ahead of <paramref name="nowUtc"/>, by node id.
    /// Keyed by variant too, so a schedule in one variant never overwrites another's badge.
    /// </summary>
    Task<IReadOnlyDictionary<Guid, ContentSchedule>> GetPendingAsync(
        DateTime nowUtc, ContentVariant variant, CancellationToken ct = default);
}
