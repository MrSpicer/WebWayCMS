using System.Collections.Concurrent;

namespace WebWayCMS.Data.Services.Caching;

/// <inheritdoc />
public class CmsCacheGeneration : ICmsCacheGeneration
{
    private long _current;
    private long _localEpoch;
    private readonly ConcurrentDictionary<Guid, Bucket> _tenants = new();

    private sealed class Bucket
    {
        public long Current;
        public long LocalEpoch;
    }

    public long Current => Interlocked.Read(ref _current);

    public string Key => $"{Current}.{Interlocked.Read(ref _localEpoch)}";

    public event Action<long>? Changed;

    public void Advance(long observed) => AdvanceCore(null, observed);

    public void AdvanceLocal()
    {
        Interlocked.Increment(ref _localEpoch);
        Changed?.Invoke(Current);
    }

    public long CurrentFor(Guid? tenantId)
        => tenantId is not { } id ? Current : Interlocked.Read(ref For(id).Current);

    public string KeyFor(Guid? tenantId)
        => tenantId is not { } id
            ? Key
            : $"{Interlocked.Read(ref For(id).Current)}.{Interlocked.Read(ref For(id).LocalEpoch)}";

    public void Advance(Guid? tenantId, long observed) => AdvanceCore(tenantId, observed);

    public void AdvanceLocal(Guid? tenantId)
    {
        if (tenantId is not { } id)
        {
            AdvanceLocal();
            return;
        }
        var bucket = For(id);
        Interlocked.Increment(ref bucket.LocalEpoch);
        Changed?.Invoke(Interlocked.Read(ref bucket.Current));
    }

    private void AdvanceCore(Guid? tenantId, long observed)
    {
        if (tenantId is not { } id)
        {
            AdvanceDefault(observed);
            return;
        }
        var bucket = For(id);
        lock (bucket)
        {
            if (observed <= bucket.Current)
                return;
            bucket.Current = observed;
        }
        Changed?.Invoke(observed);
    }

    private void AdvanceDefault(long observed)
    {
        while (true)
        {
            var current = Interlocked.Read(ref _current);
            if (observed <= current)
                return;
            if (TryMoveTo(current, observed))
                break;
        }
        Changed?.Invoke(observed);
    }

    private Bucket For(Guid tenantId) => _tenants.GetOrAdd(tenantId, static _ => new Bucket());

    /// <summary>The forward-only commit for the default bucket (tests subclass it).</summary>
    protected virtual bool TryMoveTo(long expected, long next)
        => Interlocked.CompareExchange(ref _current, next, expected) == expected;
}
