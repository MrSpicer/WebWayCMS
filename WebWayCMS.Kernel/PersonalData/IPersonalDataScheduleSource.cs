using WebWayCMS.PersonalData;

namespace WebWayCMS.PersonalData;

/// <summary>Lists the pending scheduled publishes an erased user set, so the Admin sees what the erase cancels.</summary>
public interface IPersonalDataScheduleSource
{
    /// <summary>The tenant's scheduled publishes set by <paramref name="userId"/> (pending or due), for the current tenant database.</summary>
    Task<IReadOnlyList<PersonalDataScheduledPublish>> ListScheduledPublishesAsync(string userId, CancellationToken ct = default);
}
