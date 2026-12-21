namespace WebWayCMS.Data.Services.Caching;

/// <summary>
/// This process's current view of the cross-host cache generation, per tenant. Each tenant's database
/// has its own stamp row. The default tenant (and no tenant) uses the original process-wide bucket, so
/// existing single-tenant behaviour is unchanged.
/// </summary>
public interface ICmsCacheGeneration
{
    /// <summary>The default bucket's highest observed database stamp (0 before the first observation).</summary>
    long Current { get; }

    /// <summary>The default bucket's cache-key form (database stamp plus this host's local epoch).</summary>
    string Key { get; }

    /// <summary>Raised after a bucket's key moved, with that bucket's current value. Subscribers must not throw.</summary>
    event Action<long>? Changed;

    /// <summary>Moves the default bucket forward to <paramref name="observed"/> if newer.</summary>
    void Advance(long observed);

    /// <summary>Moves only the default bucket's local epoch (shared stamp bump failed).</summary>
    void AdvanceLocal();

    /// <summary>The highest observed database stamp for <paramref name="tenantId"/> (null/empty: the default bucket).</summary>
    long CurrentFor(Guid? tenantId);

    /// <summary>The cache-key form for <paramref name="tenantId"/> (null/empty: the default bucket).</summary>
    string KeyFor(Guid? tenantId);

    /// <summary>Moves <paramref name="tenantId"/>'s bucket forward to <paramref name="observed"/> if newer.</summary>
    void Advance(Guid? tenantId, long observed);

    /// <summary>Moves only <paramref name="tenantId"/>'s local epoch.</summary>
    void AdvanceLocal(Guid? tenantId);

    /// <summary>
    /// Raised after the catalog changed (a tenant, site, host name, language or setting). Every tenant's key has moved by
    /// then. Subscribers must not throw.
    /// </summary>
    event Action? CatalogChanged;

    /// <summary>
    /// Moves every tenant's key when the catalog's stamp <paramref name="observed"/> is newer than the last one seen;
    /// always for null, a change whose stamp could not be written.
    /// </summary>
    void AdvanceCatalog(long? observed);
}
