using WebWayCMS.Data.Services.Scheduling;
using WebWayCMS.Data.Services.Variants;

namespace WebWayCMS.Scheduling;

/// <summary>The default <see cref="IContentScheduleLookup"/> (scoped): one <see cref="IContentScheduleStore.GetPendingAsync"/> per request.</summary>
public sealed class ContentScheduleLookup : IContentScheduleLookup
{
    private readonly IContentScheduleStore _store;
    private readonly IContentVariantScope _variantScope;
    private IReadOnlyDictionary<Guid, ContentSchedule>? _pending;

    public ContentScheduleLookup(IContentScheduleStore store, IContentVariantScope? variantScope = null)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _variantScope = variantScope ?? new ContentVariantScope();
    }

    public async Task<ContentSchedule?> GetAsync(Guid nodeId, CancellationToken ct = default)
    {
        _pending ??= await _store.GetPendingAsync(DateTime.UtcNow, _variantScope.Current, ct);
        return _pending.TryGetValue(nodeId, out var schedule) ? schedule : null;
    }
}
