using System.Collections.Concurrent;

using WebWayCMS.Data.Models;

namespace WebWayCMS.Data.Services.Settings;

/// <summary>
/// The stored settings of each site, kept between requests (a singleton) for <see cref="TimeToLive"/> or until
/// <see cref="Invalidate"/>, which every catalog change on any host leads to. When a reload fails, the last known settings
/// are served; with none known the read fails (<see cref="SiteSettingsUnavailableException"/>).
/// </summary>
public sealed class SiteSettingCache
{
    /// <summary>How long a change that nothing announced can go unseen.</summary>
    public static readonly TimeSpan TimeToLive = TimeSpan.FromSeconds(60);

    private readonly ConcurrentDictionary<(Guid TenantId, Guid? SiteId), Slot> _slots = new();
    private readonly TimeProvider _time;
    private long _generation;

    private sealed record Entry(IReadOnlyList<SiteSettingDTO> Rows, DateTimeOffset LoadedAt, long Generation);

    private sealed class Slot
    {
        public volatile Entry? Entry;
    }

    public SiteSettingCache(TimeProvider? time = null) => _time = time ?? TimeProvider.System;

    /// <summary>Makes the next read of every site load its settings again, over a load that is running now too.</summary>
    public void Invalidate() => Interlocked.Increment(ref _generation);

    /// <summary>The settings that apply to a site, from <paramref name="load"/> when they are not known or stale.</summary>
    public IReadOnlyList<SiteSettingDTO> Get(Guid tenantId, Guid? siteId, Func<IReadOnlyList<SiteSettingDTO>> load)
    {
        ArgumentNullException.ThrowIfNull(load);
        var slot = _slots.GetOrAdd((tenantId, siteId), static _ => new Slot());
        if (Fresh(slot) is { } known)
            return known;

        lock (slot)
        {
            if (Fresh(slot) is { } loaded)
                return loaded;

            var generation = Interlocked.Read(ref _generation);
            try
            {
                var rows = load();
                slot.Entry = new Entry(rows, _time.GetUtcNow(), generation);
                return rows;
            }
            catch (Exception ex) when (slot.Entry is { } last)
            {
                Serilog.Log.ForContext<SiteSettingCache>().Warning(ex,
                    "The settings of site {SiteId} can't be read from the database; the last known ones are used.", siteId);
                return last.Rows;
            }
        }
    }

    private IReadOnlyList<SiteSettingDTO>? Fresh(Slot slot)
        => slot.Entry is { } entry
           && entry.Generation == Interlocked.Read(ref _generation)
           && _time.GetUtcNow() - entry.LoadedAt < TimeToLive
            ? entry.Rows
            : null;
}
