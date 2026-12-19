using Microsoft.AspNetCore.DataProtection;

namespace WebWayCMS.Data.Services.Tenancy;

/// <summary>A tenant's own Data Protection key ring, persisted in that tenant's database.</summary>
public interface ITenantDataProtection
{
    Task<IDataProtectionProvider> GetAsync(Guid tenantId, string connectionString, CancellationToken ct = default);
    Task EnsureKeyRingAsync(Guid tenantId, string connectionString, CancellationToken ct = default);
}
