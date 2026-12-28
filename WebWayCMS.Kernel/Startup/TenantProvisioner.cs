using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

using Serilog;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Data.Services.Tenancy;

namespace WebWayCMS.Startup;

/// <inheritdoc cref="ITenantProvisioner"/>
/// <remarks>
/// On a host that prepares no databases a tenant stays as it is: the next periodic run of one that does provisions it.
/// </remarks>
internal sealed class TenantProvisioner : ITenantProvisioner
{
    private readonly IServiceScopeFactory _scopes;
    private readonly ITenantDatabase _database;
    private readonly ITenantConnectionResolver _connections;
    private readonly ITenantDataProtection _dataProtection;
    private readonly ITenantMirror _mirror;
    private readonly ISiteRegistry _sites;
    private readonly ISitePreparer _preparer;
    private readonly bool _prepares;
    private readonly ILogger _logger = Log.ForContext<TenantProvisioner>();

    public TenantProvisioner(
        IServiceScopeFactory scopes,
        ITenantDatabase database,
        ITenantConnectionResolver connections,
        ITenantDataProtection dataProtection,
        ITenantMirror mirror,
        ISiteRegistry sites,
        ISitePreparer preparer,
        IOptions<TenancyOptions> tenancy)
    {
        _scopes = scopes ?? throw new ArgumentNullException(nameof(scopes));
        _database = database ?? throw new ArgumentNullException(nameof(database));
        _connections = connections ?? throw new ArgumentNullException(nameof(connections));
        _dataProtection = dataProtection ?? throw new ArgumentNullException(nameof(dataProtection));
        _mirror = mirror ?? throw new ArgumentNullException(nameof(mirror));
        _sites = sites ?? throw new ArgumentNullException(nameof(sites));
        _preparer = preparer ?? throw new ArgumentNullException(nameof(preparer));
        _prepares = (tenancy ?? throw new ArgumentNullException(nameof(tenancy))).Value.PreparesDatabases;
    }

    public async Task<bool> ProvisionAsync(Guid tenantId, CancellationToken ct = default)
    {
        if (!_prepares)
            return false;

        try
        {
            // Another host may have changed the connection since this one read it.
            _connections.Invalidate(tenantId);
            await _database.MigrateAsync(tenantId, ct);
            await _dataProtection.EnsureKeyRingAsync(tenantId, await _connections.ResolveAsync(tenantId, ct), ct);
            await _mirror.MirrorAsync(tenantId, ct);
            await SetStateAsync(tenantId, TenantState.Active, [TenantState.Unavailable, TenantState.Provisioning], ct);
            _logger.Information("Provisioned tenant {TenantId}.", tenantId);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            _logger.Error(ex, "Provisioning tenant {TenantId} failed; marking it unavailable.", tenantId);
            await MarkUnavailableAsync(tenantId, ct);
            return false;
        }

        // The tenant's sites may have been created while its database was unavailable.
        return await _preparer.PrepareAsync(_sites.SiteIdsOfTenant(tenantId), failsTenant: true, ct);
    }

    public async Task MarkUnavailableAsync(Guid tenantId, CancellationToken ct = default)
    {
        try
        {
            await SetStateAsync(tenantId, TenantState.Unavailable, [TenantState.Active, TenantState.Provisioning], ct);
        }
        catch (Exception ex)
        {
            _logger.Error(ex, "Could not mark tenant {TenantId} unavailable.", tenantId);
        }
    }

    /// <summary>Changes the state unless it is another one than expected: a disabled tenant stays disabled.</summary>
    private async Task SetStateAsync(Guid tenantId, TenantState state, TenantState[] onlyFrom, CancellationToken ct)
    {
        await using var scope = _scopes.CreateAsyncScope();
        var catalog = scope.ServiceProvider.GetRequiredService<CatalogDbContext>();
        var tenant = await catalog.Tenants.FirstOrDefaultAsync(t => t.Id == tenantId && onlyFrom.Contains(t.State), ct);
        if (tenant == null)
            return;
        tenant.State = state;
        await catalog.SaveChangesAsync(ct);
        _sites.Invalidate();
    }

    public async Task ProvisionActiveAsync(CancellationToken ct = default)
    {
        foreach (var (id, _) in await TenantsAsync(ct))
            await ProvisionAsync(id, ct);
    }

    public async Task ReconcileAsync(CancellationToken ct = default)
    {
        foreach (var (id, state) in await TenantsAsync(ct))
        {
            if (state == TenantState.Active)
                await _mirror.TryMirrorAsync(id, ct);
            else
                await ProvisionAsync(id, ct);
        }
        // Again for one whose database could not be reached when it was turned off.
        foreach (var (id, _) in await TenantsAsync(ct, disabled: true))
            await _mirror.TryMarkDisabledAsync(id, ct);
    }

    /// <summary>The tenants with a database of their own that are not turned off (or only those that are).</summary>
    private async Task<List<(Guid Id, TenantState State)>> TenantsAsync(CancellationToken ct, bool disabled = false)
    {
        await using var scope = _scopes.CreateAsyncScope();
        var tenants = await scope.ServiceProvider.GetRequiredService<CatalogDbContext>().Tenants.AsNoTracking()
            .Where(t => !t.IsDefault && (t.State == TenantState.Disabled) == disabled && t.ConnectionString != null)
            .OrderBy(t => t.CreatedUtc).ThenBy(t => t.Id)
            .Select(t => new { t.Id, t.State }).ToListAsync(ct);
        return tenants.Select(t => (t.Id, t.State)).ToList();
    }
}
