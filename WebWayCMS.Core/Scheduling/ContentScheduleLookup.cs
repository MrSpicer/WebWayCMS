using WebWayCMS.Data.Services.Scheduling;

namespace WebWayCMS.Scheduling;

/// <summary>The default <see cref="IContentScheduleLookup"/> (scoped): one <see cref="IContentScheduleStore.GetPendingAsync"/> per request.</summary>
public sealed class ContentScheduleLookup : IContentScheduleLookup
{
    private readonly IContentScheduleStore _store;
    private IReadOnlyDictionary<Guid, ContentSchedule>? _pending;

    public ContentScheduleLookup(IContentScheduleStore store)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
    }

    public async Task<ContentSchedule?> GetAsync(Guid nodeId, CancellationToken ct = default)
    {
        _pending ??= await _store.GetPendingAsync(DateTime.UtcNow, ct);
        return _pending.TryGetValue(nodeId, out var schedule) ? schedule : null;
    }
}
