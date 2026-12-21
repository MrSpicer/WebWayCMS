using System.Diagnostics.CodeAnalysis;

using System.ComponentModel;

using ModelContextProtocol;
using ModelContextProtocol.Server;

using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Tenancy;
using WebWayCMS.Data.Services.Users;

namespace WebWayCMS.Mcp;

/// <summary>System-Admin MCP tools for managing tenants: list, create (provisioning runs), update and state.</summary>
[McpServerToolType]
[ExcludeFromCodeCoverage]
public sealed class TenantToolset
{
    private readonly ITenantService _tenants;
    private readonly IMcpCaller _caller;
    private readonly ISiteGrantService? _grants;
    private readonly IEnumerable<ICatalogGuard>? _guards;

    public TenantToolset(ITenantService tenants, IMcpCaller caller, ISiteGrantService? grants = null, IEnumerable<ICatalogGuard>? guards = null)
    {
        _tenants = tenants ?? throw new ArgumentNullException(nameof(tenants));
        _caller = caller ?? throw new ArgumentNullException(nameof(caller));
        _grants = grants;
        _guards = guards;
    }

    [McpServerTool(Name = "list_tenants", ReadOnly = true, OpenWorld = false)]
    [Description("Lists the catalog's tenants (id, name, default flag, state).")]
    public async Task<IReadOnlyList<McpTenantInfo>> ListTenants(CancellationToken ct = default)
    {
        await CatalogMcpHelpers.RequireSystemAdminAsync(_caller, _grants, ct);
        return (await _tenants.ListAsync(ct))
            .Select(t => new McpTenantInfo(t.Id, t.Name, t.IsDefault, t.State.ToString())).ToList();
    }

    [McpServerTool(Name = "create_tenant", Destructive = false, OpenWorld = true)]
    [Description("Creates a tenant with its own database and provisions it immediately.")]
    public async Task<McpTenantInfo> CreateTenant(
        [Description("The tenant's display name.")] string name,
        [Description("The connection string of the tenant's own database.")] string connectionString,
        CancellationToken ct = default)
    {
        await CatalogMcpHelpers.RequireSystemAdminAsync(_caller, _grants, ct);
        if (string.IsNullOrWhiteSpace(connectionString))
            throw new McpException(TenantService.ConnectionRequiredMessage);
        await CatalogMcpHelpers.CheckGuardsAsync(_guards, new CatalogOperation("create_tenant"), _caller, ct);
        var tenant = await StoringSecretsAsync(() => _tenants.CreateAsync(name, connectionString, ct));
        return new McpTenantInfo(tenant.Id, tenant.Name, tenant.IsDefault, tenant.State.ToString());
    }

    [McpServerTool(Name = "update_tenant", Destructive = false, OpenWorld = true)]
    [Description("Updates a tenant's name and/or connection string. Another database is provisioned immediately, unless the tenant is disabled.")]
    public async Task<McpTenantInfo> UpdateTenant(
        [Description("The tenant id.")] Guid id,
        [Description("New name (omitted keeps it).")] string? name = null,
        [Description("New connection string (omitted keeps it).")] string? connectionString = null,
        CancellationToken ct = default)
    {
        await CatalogMcpHelpers.RequireSystemAdminAsync(_caller, _grants, ct);
        await CatalogMcpHelpers.CheckGuardsAsync(_guards, new CatalogOperation("update_tenant", id), _caller, ct);
        var existing = await _tenants.GetAsync(id, ct) ?? throw new McpException($"No tenant found with id '{id}'.");
        var update = existing with { Name = name ?? existing.Name, ConnectionString = connectionString ?? existing.ConnectionString };
        var (success, error) = await StoringSecretsAsync(() => _tenants.UpdateAsync(update, ct));
        if (!success)
            throw new McpException(error ?? "The tenant could not be updated.");
        var saved = await _tenants.GetAsync(id, ct) ?? throw new McpException($"No tenant found with id '{id}'.");
        return new McpTenantInfo(saved.Id, saved.Name, saved.IsDefault, saved.State.ToString());
    }

    /// <summary>Shows the caller why the installation may not store a connection string (<see cref="ITenantSecretPolicy"/>).</summary>
    private static async Task<T> StoringSecretsAsync<T>(Func<Task<T>> run)
    {
        try
        {
            return await run();
        }
        catch (InvalidOperationException ex)
        {
            throw new McpException(ex.Message);
        }
    }

    [McpServerTool(Name = "set_tenant_state", Destructive = true, OpenWorld = false)]
    [Description("Sets a tenant's state: Active, Unavailable or Disabled. Activating provisions immediately.")]
    public async Task<McpTenantInfo> SetTenantState(
        [Description("The tenant id.")] Guid id,
        [Description("Active, Unavailable or Disabled.")] string state,
        CancellationToken ct = default)
    {
        await CatalogMcpHelpers.RequireSystemAdminAsync(_caller, _grants, ct);
        if (!CatalogMcpHelpers.TryParseState(state, out var parsed))
            throw new McpException($"Unknown tenant state '{state}'. Use Active, Unavailable or Disabled.");
        await CatalogMcpHelpers.CheckGuardsAsync(_guards, new CatalogOperation("set_tenant_state", id), _caller, ct);
        var (success, error) = await _tenants.SetStateAsync(id, parsed, ct);
        if (!success)
            throw new McpException(error ?? "The tenant state could not be changed.");
        var saved = await _tenants.GetAsync(id, ct) ?? throw new McpException($"No tenant found with id '{id}'.");
        return new McpTenantInfo(saved.Id, saved.Name, saved.IsDefault, saved.State.ToString());
    }
}
