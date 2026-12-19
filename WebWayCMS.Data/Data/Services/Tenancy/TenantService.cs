using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;

namespace WebWayCMS.Data.Services.Tenancy;

/// <inheritdoc cref="ITenantService"/>
public sealed class TenantService : ITenantService
{
    private readonly CatalogDbContext _catalog;
    private readonly ITenantProvisioner _provisioner;
    private readonly IDataProtectionProvider? _dataProtection;

    public TenantService(CatalogDbContext catalog, ITenantProvisioner provisioner, IDataProtectionProvider? dataProtection = null)
    {
        _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
        _provisioner = provisioner ?? throw new ArgumentNullException(nameof(provisioner));
        _dataProtection = dataProtection;
    }

    public async Task<IReadOnlyList<TenantDTO>> ListAsync(CancellationToken ct = default)
        => await _catalog.Tenants.AsNoTracking().OrderByDescending(t => t.IsDefault).ThenBy(t => t.Name).ToListAsync(ct);

    public Task<TenantDTO?> GetAsync(Guid id, CancellationToken ct = default)
        => _catalog.Tenants.AsNoTracking().FirstOrDefaultAsync(t => t.Id == id, ct);

    public async Task<TenantDTO> CreateAsync(string name, string? connectionString, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        var tenant = new TenantDTO
        {
            Id = Guid.NewGuid(),
            Name = name.Trim(),
            ConnectionString = string.IsNullOrWhiteSpace(connectionString)
                ? null : TenantConnectionSecret.Protect(_dataProtection, connectionString),
            State = TenantState.Active,
            CreatedUtc = DateTime.UtcNow
        };
        _catalog.Tenants.Add(tenant);
        await _catalog.SaveChangesAsync(ct);
        await _provisioner.ProvisionAsync(tenant.Id, ct);
        return tenant;
    }

    public async Task<(bool Success, string? ErrorMessage)> UpdateAsync(TenantDTO tenant, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(tenant);
        if (string.IsNullOrWhiteSpace(tenant.Name))
            return (false, "A tenant name is required.");
        var existing = await _catalog.Tenants.FirstOrDefaultAsync(t => t.Id == tenant.Id, ct);
        if (existing == null)
            return (false, "Tenant not found.");
        existing.Name = tenant.Name.Trim();
        if (!existing.IsDefault)
            existing.ConnectionString = string.IsNullOrWhiteSpace(tenant.ConnectionString)
                ? existing.ConnectionString
                : TenantConnectionSecret.Protect(_dataProtection, tenant.ConnectionString);
        await _catalog.SaveChangesAsync(ct);
        return (true, null);
    }

    public async Task EnsureAsync(Guid id, string name, string? connectionString, CancellationToken ct = default)
    {
        if (await _catalog.Tenants.AnyAsync(t => t.Id == id, ct))
            return;
        _catalog.Tenants.Add(new TenantDTO
        {
            Id = id,
            Name = string.IsNullOrWhiteSpace(name) ? "Tenant" : name.Trim(),
            IsDefault = false,
            ConnectionString = string.IsNullOrWhiteSpace(connectionString)
                ? null : TenantConnectionSecret.Protect(_dataProtection, connectionString),
            State = TenantState.Active,
            CreatedUtc = DateTime.UtcNow
        });
        await _catalog.SaveChangesAsync(ct);
        await _provisioner.ProvisionAsync(id, ct);
    }

    public async Task<(bool Success, string? ErrorMessage)> SetStateAsync(Guid id, TenantState state, CancellationToken ct = default)
    {
        var existing = await _catalog.Tenants.FirstOrDefaultAsync(t => t.Id == id, ct);
        if (existing == null)
            return (false, "Tenant not found.");
        if (existing.IsDefault && state != TenantState.Active)
            return (false, "The default tenant cannot be disabled.");
        existing.State = state;
        await _catalog.SaveChangesAsync(ct);
        if (state == TenantState.Active)
            await _provisioner.ProvisionAsync(id, ct);
        return (true, null);
    }
}
