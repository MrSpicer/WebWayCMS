using System.Collections.Concurrent;

using Microsoft.Extensions.DependencyInjection;

using WebWayCMS.Data.Services.Sites;

namespace WebWayCMS.Data.Services.Registrations;

/// <summary>
/// The snapshot a singleton registry (routes, widgets, page controllers, form components) serves, loaded from
/// the database on a fresh scope and kept for a time-to-live. <see cref="GetAsync"/> is the load path: it waits on
/// a <see cref="SemaphoreSlim"/> (no thread is blocked while the database answers) and, under it, re-checks
/// freshness so concurrent callers share one load. <see cref="Get"/> serves the same snapshot to callers that
/// cannot await; only when the snapshot is stale does it block on the load.
/// </summary>
/// <remarks>
/// <see cref="Invalidate"/> bumps a generation: a load that was already running when it was called stores a
/// snapshot that is stale on arrival, so an invalidation is never lost to a racing load. A failed load is
/// logged and serves the last good snapshot (the empty value before the first success); the next call retries.
/// A snapshot that <c>isUsable</c> rejects (e.g. an empty list before the boot seed has run) is never fresh.
/// <para>
/// A registry of site content (routes, widgets, page controllers) passes the <see cref="ISiteContext"/>: each read then
/// serves the current site's own snapshot, loaded in that site's <see cref="ISiteScope"/>. One <see cref="Invalidate"/>
/// makes every site's stale. A registry whose rows belong to no site passes none and has one snapshot.
/// </para>
/// </remarks>
public sealed class RegistryCache<T> where T : class
{
    private readonly string _name;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly Func<IServiceProvider, CancellationToken, Task<T>> _load;
    private readonly TimeSpan _timeToLive;
    private readonly Func<T, bool> _isUsable;
    private readonly TimeProvider _time;
    private readonly ISiteContext? _siteContext;
    private readonly Entry _empty;
    private readonly ConcurrentDictionary<Guid, Slot> _slots = new();

    private long _generation;

    private sealed record Entry(T Value, DateTimeOffset LoadedAt, long Generation, bool Loaded);

    /// <summary>One site's snapshot and the gate its loads share.</summary>
    private sealed class Slot(Guid? siteId, Entry entry)
    {
        public readonly SemaphoreSlim Gate = new(1, 1);

        public volatile Entry Entry = entry;

        public Guid? SiteId { get; } = siteId;
    }

    /// <param name="name">The registry's name, for the failed-load warning (e.g. "widget").</param>
    /// <param name="siteContext">The current site, for a registry of site content; null when its rows belong to no site.</param>
    public RegistryCache(
        string name,
        IServiceScopeFactory scopeFactory,
        Func<IServiceProvider, CancellationToken, Task<T>> load,
        T empty,
        TimeSpan timeToLive,
        Func<T, bool>? isUsable = null,
        TimeProvider? time = null,
        ISiteContext? siteContext = null)
    {
        _name = name ?? throw new ArgumentNullException(nameof(name));
        _scopeFactory = scopeFactory ?? throw new ArgumentNullException(nameof(scopeFactory));
        _load = load ?? throw new ArgumentNullException(nameof(load));
        ArgumentNullException.ThrowIfNull(empty);
        _timeToLive = timeToLive;
        _isUsable = isUsable ?? (_ => true);
        _time = time ?? TimeProvider.System;
        _siteContext = siteContext;
        _empty = new Entry(empty, DateTimeOffset.MinValue, 0, Loaded: false);
    }

    /// <summary>The current snapshot, loading it (asynchronously) when it is missing, stale or invalidated.</summary>
    public async Task<T> GetAsync(CancellationToken ct = default)
    {
        var slot = CurrentSlot();
        if (Fresh(slot.Entry) is { } value)
            return value;

        await slot.Gate.WaitAsync(ct);
        try
        {
            return Fresh(slot.Entry) ?? await LoadAsync(slot, ct);
        }
        finally
        {
            slot.Gate.Release();
        }
    }

    /// <summary>
    /// <see cref="GetAsync"/> for a caller that cannot await. It reads the snapshot without blocking while it is
    /// fresh; a stale one is reloaded on this thread.
    /// </summary>
    public T Get()
    {
        var slot = CurrentSlot();
        if (Fresh(slot.Entry) is { } value)
            return value;

        slot.Gate.Wait();
        try
        {
            return Fresh(slot.Entry) ?? LoadAsync(slot, CancellationToken.None).GetAwaiter().GetResult();
        }
        finally
        {
            slot.Gate.Release();
        }
    }

    /// <summary>Makes the next read of every site reload, including over a load that is running now.</summary>
    public void Invalidate() => Interlocked.Increment(ref _generation);

    private Slot CurrentSlot()
    {
        var siteId = _siteContext?.SiteId;
        return _slots.GetOrAdd(siteId ?? Guid.Empty, (_, state) => new Slot(state.siteId, state._empty), (siteId, _empty));
    }

    private T? Fresh(Entry entry)
        => entry.Loaded
           && entry.Generation == Interlocked.Read(ref _generation)
           && _time.GetUtcNow() - entry.LoadedAt < _timeToLive
           && _isUsable(entry.Value)
            ? entry.Value
            : null;

    private async Task<T> LoadAsync(Slot slot, CancellationToken ct)
    {
        var generation = Interlocked.Read(ref _generation);
        try
        {
            using var site = slot.SiteId is { } siteId ? new SiteScope().Use(siteId) : null;
            await using var scope = _scopeFactory.CreateAsyncScope();
            var value = await _load(scope.ServiceProvider, ct);
            slot.Entry = new Entry(value, _time.GetUtcNow(), generation, Loaded: true);
            return value;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            Serilog.Log.ForContext<RegistryCache<T>>()
                .Warning(ex, "Failed to load the {Registry} registry from the database.", _name);
            return slot.Entry.Value;
        }
    }
}
