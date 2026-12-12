using Microsoft.Extensions.DependencyInjection;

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
/// </remarks>
public sealed class RegistryCache<T> where T : class
{
    private readonly string _name;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly Func<IServiceProvider, CancellationToken, Task<T>> _load;
    private readonly TimeSpan _timeToLive;
    private readonly Func<T, bool> _isUsable;
    private readonly TimeProvider _time;
    private readonly SemaphoreSlim _gate = new(1, 1);

    private volatile Entry _entry;
    private long _generation;

    private sealed record Entry(T Value, DateTimeOffset LoadedAt, long Generation, bool Loaded);

    /// <param name="name">The registry's name, for the failed-load warning (e.g. "widget").</param>
    public RegistryCache(
        string name,
        IServiceScopeFactory scopeFactory,
        Func<IServiceProvider, CancellationToken, Task<T>> load,
        T empty,
        TimeSpan timeToLive,
        Func<T, bool>? isUsable = null,
        TimeProvider? time = null)
    {
        _name = name ?? throw new ArgumentNullException(nameof(name));
        _scopeFactory = scopeFactory ?? throw new ArgumentNullException(nameof(scopeFactory));
        _load = load ?? throw new ArgumentNullException(nameof(load));
        ArgumentNullException.ThrowIfNull(empty);
        _timeToLive = timeToLive;
        _isUsable = isUsable ?? (_ => true);
        _time = time ?? TimeProvider.System;
        _entry = new Entry(empty, DateTimeOffset.MinValue, 0, Loaded: false);
    }

    /// <summary>The current snapshot, loading it (asynchronously) when it is missing, stale or invalidated.</summary>
    public async Task<T> GetAsync(CancellationToken ct = default)
    {
        if (Fresh(_entry) is { } value)
            return value;

        await _gate.WaitAsync(ct);
        try
        {
            return Fresh(_entry) ?? await LoadAsync(ct);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>
    /// <see cref="GetAsync"/> for a caller that cannot await. It reads the snapshot without blocking while it is
    /// fresh; a stale one is reloaded on this thread.
    /// </summary>
    public T Get()
    {
        if (Fresh(_entry) is { } value)
            return value;

        _gate.Wait();
        try
        {
            return Fresh(_entry) ?? LoadAsync(CancellationToken.None).GetAwaiter().GetResult();
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Makes the next read reload, including over a load that is running now.</summary>
    public void Invalidate() => Interlocked.Increment(ref _generation);

    private T? Fresh(Entry entry)
        => entry.Loaded
           && entry.Generation == Interlocked.Read(ref _generation)
           && _time.GetUtcNow() - entry.LoadedAt < _timeToLive
           && _isUsable(entry.Value)
            ? entry.Value
            : null;

    private async Task<T> LoadAsync(CancellationToken ct)
    {
        var generation = Interlocked.Read(ref _generation);
        try
        {
            await using var scope = _scopeFactory.CreateAsyncScope();
            var value = await _load(scope.ServiceProvider, ct);
            _entry = new Entry(value, _time.GetUtcNow(), generation, Loaded: true);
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
            return _entry.Value;
        }
    }
}
