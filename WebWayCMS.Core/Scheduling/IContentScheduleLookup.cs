using WebWayCMS.Data.Services.Scheduling;

namespace WebWayCMS.Scheduling;

/// <summary>The pending schedules of the current request, read once (for admin list status badges).</summary>
public interface IContentScheduleLookup
{
    /// <summary><paramref name="nodeId"/>'s pending schedule, or null when it has none.</summary>
    Task<ContentSchedule?> GetAsync(Guid nodeId, CancellationToken ct = default);
}
