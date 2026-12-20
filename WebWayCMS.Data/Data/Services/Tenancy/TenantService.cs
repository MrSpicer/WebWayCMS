using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;

namespace WebWayCMS.Data.Services.Tenancy;

/// <inheritdoc cref="ITenantService"/>
public sealed class TenantService : ITenantService
{
    public const string ConnectionRequiredMessage = "A tenant needs the connection string of its own database.";

    private readonly CatalogDbContext _catalog;
    private readonly ITenantProvisioner _provisioner;
    private readonly IDataProtectionProvider? _dataProtection;

    public TenantService(CatalogDbContext catalog, ITenantProvisioner provisioner, IDataProtectionProvider? dataProtection = null)
    {
        _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
        _provisioner = provisioner ?? throw new ArgumentNullException(nameof(provisioner));
        _dataProtection = dataProtection;
    }

    internal static string NoConnectionMessage(Guid tenantId)
        => $"Tenant {tenantId} has no connection string, so its database can't be opened.";

    public async Task<IReadOnlyList<TenantDTO>> ListAsync(CancellationToken ct = default)
        => await _catalog.Tenants.AsNoTracking().OrderByDescending(t => t.IsDefault).ThenBy(t => t.Name).ToListAsync(ct);

    public Task<TenantDTO?> GetAsync(Guid id, CancellationToken ct = default)
        => _catalog.Tenants.AsNoTracking().FirstOrDefaultAsync(t => t.Id == id, ct);

    public async Task<TenantDTO> CreateAsync(string name, string? connectionString, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        // Without a database the tenant can't serve anything: its hosts answer 503 until it has one.
        var hasDatabase = !string.IsNullOrWhiteSpace(connectionString);
        var tenant = new TenantDTO
        {
            Id = Guid.NewGuid(),
            Name = name.Trim(),
            ConnectionString = hasDatabase ? TenantConnectionSecret.Protect(_dataProtection, connectionString!) : null,
            State = hasDatabase ? TenantState.Active : TenantState.Unavailable,
            CreatedUtc = DateTime.UtcNow
        };
        _catalog.Tenants.Add(tenant);
        await _catalog.SaveChangesAsync(ct);
        if (hasDatabase)
        {
            await _provisioner.ProvisionAsync(tenant.Id, ct);
            // Provisioning marks a tenant it can't reach unavailable, on a context of its own.
            await _catalog.Entry(tenant).ReloadAsync(ct);
        }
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
        // The stored value comes back from GetAsync already protected: protecting it again would make it unreadable.
        if (!existing.IsDefault && !string.IsNullOrWhiteSpace(tenant.ConnectionString)
            && tenant.ConnectionString != existing.ConnectionString)
            existing.ConnectionString = TenantConnectionSecret.Protect(_dataProtection, tenant.ConnectionString);
        await _catalog.SaveChangesAsync(ct);
        return (true, null);
    }

    public async Task EnsureAsync(Guid id, string name, string? connectionString, CancellationToken ct = default)
    {
        if (await _catalog.Tenants.AnyAsync(t => t.Id == id, ct))
            return;
        var hasDatabase = !string.IsNullOrWhiteSpace(connectionString);
        _catalog.Tenants.Add(new TenantDTO
        {
            Id = id,
            Name = string.IsNullOrWhiteSpace(name) ? "Tenant" : name.Trim(),
            IsDefault = false,
            ConnectionString = hasDatabase ? TenantConnectionSecret.Protect(_dataProtection, connectionString!) : null,
            State = hasDatabase ? TenantState.Active : TenantState.Unavailable,
            CreatedUtc = DateTime.UtcNow
        });
        await _catalog.SaveChangesAsync(ct);
        if (hasDatabase)
            await _provisioner.ProvisionAsync(id, ct);
    }

    public async Task<(bool Success, string? ErrorMessage)> SetStateAsync(Guid id, TenantState state, CancellationToken ct = default)
    {
        var existing = await _catalog.Tenants.FirstOrDefaultAsync(t => t.Id == id, ct);
        if (existing == null)
            return (false, "Tenant not found.");
        if (existing.IsDefault && state != TenantState.Active)
            return (false, "The default tenant cannot be disabled.");
        if (!existing.IsDefault && state == TenantState.Active && string.IsNullOrWhiteSpace(existing.ConnectionString))
            return (false, ConnectionRequiredMessage);
        existing.State = state;
        await _catalog.SaveChangesAsync(ct);
        if (state == TenantState.Active)
            await _provisioner.ProvisionAsync(id, ct);
        return (true, null);
    }
}
