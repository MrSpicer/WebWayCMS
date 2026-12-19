using System.Diagnostics.CodeAnalysis;

using System.ComponentModel;

using ModelContextProtocol;
using ModelContextProtocol.Server;

using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Data.Services.Tenancy;
using WebWayCMS.Data.Services.Users;

namespace WebWayCMS.Mcp;

/// <summary>MCP tools to read and change scoped role grants for a site (site Admin) or tenant/system (system Admin).</summary>
[McpServerToolType]
[ExcludeFromCodeCoverage]
public sealed class SiteGrantToolset
{
    private readonly ISiteGrantService _grants;
    private readonly ISiteContext _siteContext;
    private readonly ISiteRegistry _sites;
    private readonly IMcpCaller _caller;
    private readonly ITenantContext _tenantContext;
    private readonly IEnumerable<ICatalogGuard>? _guards;

    public SiteGrantToolset(
        ISiteGrantService grants,
        ISiteContext siteContext,
        ISiteRegistry sites,
        IMcpCaller caller,
        ITenantContext tenantContext,
        IEnumerable<ICatalogGuard>? guards = null)
    {
        _grants = grants ?? throw new ArgumentNullException(nameof(grants));
        _siteContext = siteContext ?? throw new ArgumentNullException(nameof(siteContext));
        _sites = sites ?? throw new ArgumentNullException(nameof(sites));
        _caller = caller ?? throw new ArgumentNullException(nameof(caller));
        _tenantContext = tenantContext ?? throw new ArgumentNullException(nameof(tenantContext));
        _guards = guards;
    }

    [McpServerTool(Name = "list_site_grants", ReadOnly = true, OpenWorld = false)]
    [Description("Lists the grants that apply to a site (system, its tenant, and the site itself). Site Admins may list their own site.")]
    public async Task<IReadOnlyList<SiteGrantDTO>> ListSiteGrants(
        [Description("The site id (omitted: the current site).")] Guid? siteId = null,
        CancellationToken ct = default)
    {
        var site = siteId ?? _siteContext.SiteId ?? throw new McpException("No site is set.");
        var tenant = _sites.TenantOfSite(site) ?? _tenantContext.TenantId;
        await CatalogMcpHelpers.RequireSiteAdminAsync(_caller, _grants, site, tenant, ct);
        return await _grants.ListForSiteAsync(site, tenant, ct);
    }

    [McpServerTool(Name = "set_site_grants", Destructive = true, OpenWorld = false)]
    [Description("Replaces a user's grants at Site, Tenant or System scope. Site grants need an Admin of that site; tenant/system grants need a system Admin.")]
    public async Task<McpDeleteResult> SetSiteGrants(
        [Description("The user's id.")] string userId,
        [Description("The complete list of roles for the scope.")] string[] roles,
        [Description("Site, Tenant or System (default Site).")] string? scope = null,
        [Description("The site or tenant id (omitted: the current site/tenant).")] Guid? scopeId = null,
        CancellationToken ct = default)
    {
        if (!CatalogMcpHelpers.TryParseGrantScope(scope, out var grantScope))
            throw new McpException($"Unknown grant scope '{scope}'. Use Site, Tenant or System.");
        Guid? target = grantScope switch
        {
            SiteGrantScope.System => null,
            SiteGrantScope.Site => scopeId ?? _siteContext.SiteId,
            _ => scopeId ?? _tenantContext.TenantId
        };
        if (grantScope == SiteGrantScope.Site)
        {
            if (target == null)
                throw new McpException("No site is set.");
            await CatalogMcpHelpers.RequireSiteAdminAsync(_caller, _grants, target.Value, _sites.TenantOfSite(target.Value), ct);
        }
        else
        {
            await CatalogMcpHelpers.RequireSystemAdminAsync(_caller, _grants, ct);
        }
        await CatalogMcpHelpers.CheckGuardsAsync(_guards, new CatalogOperation("set_site_grants", null, target), _caller, ct);
        var (success, error) = await _grants.SetGrantsAsync(userId, roles ?? [], grantScope, target, ct);
        if (!success)
            throw new McpException(error ?? "The grants could not be saved.");
        return new McpDeleteResult(true);
    }
}
