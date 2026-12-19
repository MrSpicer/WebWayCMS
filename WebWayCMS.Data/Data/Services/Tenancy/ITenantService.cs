using WebWayCMS.Data.Models;

namespace WebWayCMS.Data.Services.Tenancy;

/// <summary>CRUD seam over the catalog's tenants; creating one provisions its database immediately.</summary>
public interface ITenantService
{
    Task<IReadOnlyList<TenantDTO>> ListAsync(CancellationToken ct = default);
    Task<TenantDTO?> GetAsync(Guid id, CancellationToken ct = default);
    Task<TenantDTO> CreateAsync(string name, string? connectionString, CancellationToken ct = default);
    Task<(bool Success, string? ErrorMessage)> UpdateAsync(TenantDTO tenant, CancellationToken ct = default);
    Task<(bool Success, string? ErrorMessage)> SetStateAsync(Guid id, TenantState state, CancellationToken ct = default);

    /// <summary>Ensures a declared tenant exists (seed files): creates it with a protected connection string, else leaves it.</summary>
    Task EnsureAsync(Guid id, string name, string? connectionString, CancellationToken ct = default);
}
