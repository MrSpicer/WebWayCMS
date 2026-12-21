namespace WebWayCMS.Data.Services.Tenancy;

/// <summary>Migrates a tenant database, writes its site mirror rows and marks it unavailable on failure.</summary>
public interface ITenantProvisioner
{
    /// <summary>
    /// Provisions <paramref name="tenantId"/>: migrates its database, creates its key ring, copies its sites there and
    /// prepares them. An unavailable or new tenant is active when it worked; false and TenantState.Unavailable when it
    /// failed. False with the state unchanged on a host that prepares no databases.
    /// </summary>
    Task<bool> ProvisionAsync(Guid tenantId, CancellationToken ct = default);

    /// <summary>
    /// Provisions every non-default tenant that has a database and is not disabled, isolating failures. Unavailable
    /// ones are tried again.
    /// </summary>
    Task ProvisionActiveAsync(CancellationToken ct = default);

    /// <summary>
    /// Copies the catalog to the databases of the active tenants again and provisions the unavailable and unfinished ones,
    /// isolating failures.
    /// </summary>
    Task ReconcileAsync(CancellationToken ct = default);

    /// <summary>Takes a tenant out of service after a failure (its hosts answer 503); never throws.</summary>
    Task MarkUnavailableAsync(Guid tenantId, CancellationToken ct = default);
}
