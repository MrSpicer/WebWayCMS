namespace WebWayCMS.Data.Services.Tenancy;

/// <summary>Migrates a tenant database, writes its site mirror rows and marks it unavailable on failure.</summary>
public interface ITenantProvisioner
{
    /// <summary>Provisions <paramref name="tenantId"/>; false and TenantState.Unavailable when it failed.</summary>
    Task<bool> ProvisionAsync(Guid tenantId, CancellationToken ct = default);

    /// <summary>Provisions every active non-default tenant, isolating failures.</summary>
    Task ProvisionActiveAsync(CancellationToken ct = default);
}
