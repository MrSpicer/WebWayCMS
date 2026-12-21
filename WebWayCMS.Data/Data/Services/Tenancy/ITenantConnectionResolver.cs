namespace WebWayCMS.Data.Services.Tenancy;

/// <summary>Resolves a tenant to the database connection string its content lives in.</summary>
public interface ITenantConnectionResolver
{
    /// <summary>The connection string for <paramref name="tenantId"/>; null/unknown resolves the default tenant's main connection.</summary>
    Task<string> ResolveAsync(Guid? tenantId, CancellationToken ct = default);

    /// <summary>The main (catalog and default tenant) connection string.</summary>
    string MainConnectionString { get; }

    /// <summary>Forgets the known connection of <paramref name="tenantId"/>, or of every tenant when null.</summary>
    void Invalidate(Guid? tenantId = null);
}
