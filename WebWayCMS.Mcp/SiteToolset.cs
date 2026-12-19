using System.Diagnostics.CodeAnalysis;

using System.ComponentModel;

using ModelContextProtocol.Server;

using ModelContextProtocol;

using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Data.Services.Tenancy;
using WebWayCMS.Data.Services.Users;

namespace WebWayCMS.Mcp;

/// <summary>
/// Read-only MCP tools for sites. Every content item and route belongs to a site; the tools act on the current site.
/// Sites are created at boot (from the content seed's site block, or generated), never over MCP.
/// </summary>
[McpServerToolType]
[ExcludeFromCodeCoverage]
public sealed class SiteToolset
{
    private readonly ISiteService _sites;
    private readonly ISiteContext _siteContext;
    private readonly IMcpCaller? _caller;
    private readonly ISiteGrantService? _grants;
    private readonly ISiteRegistry? _registry;
    private readonly IEnumerable<ICatalogGuard>? _guards;

    public SiteToolset(
        ISiteService sites,
        ISiteContext siteContext,
        IMcpCaller? caller = null,
        ISiteGrantService? grants = null,
        ISiteRegistry? registry = null,
        IEnumerable<ICatalogGuard>? guards = null)
    {
        _sites = sites ?? throw new ArgumentNullException(nameof(sites));
        _siteContext = siteContext ?? throw new ArgumentNullException(nameof(siteContext));
        _caller = caller;
        _grants = grants;
        _registry = registry;
        _guards = guards;
    }

    [McpServerTool(Name = "list_sites", ReadOnly = true, OpenWorld = false)]
    [Description("Lists the CMS's sites (the default first) with their host names, marking the current site: the one every other tool reads and writes.")]
    public async Task<IReadOnlyList<McpSiteInfo>> ListSites(CancellationToken ct = default)
    {
        var current = _siteContext.SiteId;
        var sites = await _sites.ListAsync(ct);
        if (_caller?.User != null && _grants != null && _registry != null)
        {
            var visible = await _grants.VisibleSiteIdsAsync(
                _caller.User, sites.Select(s => s.Id).ToList(), id => _registry.TenantOfSite(id), ct);
            var visibleSet = visible.ToHashSet();
            sites = sites.Where(s => visibleSet.Contains(s.Id)).ToList();
        }
        return sites
            .Select(s => new McpSiteInfo(
                s.Id, s.Name, s.IsDefault, s.Id == current, s.Hostnames, s.DefaultPageLayoutNodeId,
                s.Cultures?.Select(c => new McpSiteCulture(c.Culture, c.IsDefault, c.IsPublic)).ToList()))
            .ToList();
    }

    [McpServerTool(Name = "create_site", Destructive = false, OpenWorld = false)]
    [Description("Creates a non-default site in a tenant with its host names and languages.")]
    public async Task<McpSiteInfo> CreateSite(
        string name,
        string[]? hostnames = null,
        string[]? cultures = null,
        Guid? tenantId = null,
        CancellationToken ct = default)
    {
        await CatalogMcpHelpers.RequireSystemAdminAsync(_caller, _grants, ct);
        if (string.IsNullOrWhiteSpace(name))
            throw new McpException("A site name is required.");
        await CatalogMcpHelpers.CheckGuardsAsync(_guards, new CatalogOperation("create_site", tenantId), _caller, ct);
        var definition = new SiteDefinition(Guid.NewGuid(), name.Trim(), hostnames ?? [], "mcp")
        {
            TenantId = tenantId,
            Cultures = (cultures ?? []).Select((c, i) => new SiteCultureDefinition(c, i == 0)).ToList()
        };
        var created = await _sites.CreateAsync(definition, ct)
            ?? throw new McpException("The site could not be created.");
        return ToInfo(created);
    }

    [McpServerTool(Name = "update_site", Destructive = false, OpenWorld = false)]
    [Description("Updates a site's name, host names or languages.")]
    public async Task<McpSiteInfo> UpdateSite(
        Guid siteId,
        string? name = null,
        string[]? hostnames = null,
        string[]? cultures = null,
        CancellationToken ct = default)
    {
        await CatalogMcpHelpers.RequireSystemAdminAsync(_caller, _grants, ct);
        var existing = await _sites.GetAsync(siteId, ct) ?? throw new McpException($"No site found with id '{siteId}'.");
        await CatalogMcpHelpers.CheckGuardsAsync(_guards, new CatalogOperation("update_site", null, siteId), _caller, ct);
        if (name != null && hostnames == null && cultures == null)
        {
            if (!await _sites.RenameAsync(siteId, name, ct))
                throw new McpException("The site could not be renamed.");
        }
        else
        {
            var definition = new SiteDefinition(siteId, name, hostnames ?? [], "mcp")
            {
                Cultures = cultures == null ? [] : cultures.Select((c, i) => new SiteCultureDefinition(c, i == 0)).ToList()
            };
            await _sites.EnsureSitesAsync([definition], ct);
        }
        var updated = await _sites.GetAsync(siteId, ct) ?? throw new McpException($"No site found with id '{siteId}'.");
        return ToInfo(updated);
    }

    [McpServerTool(Name = "delete_site", Destructive = true, OpenWorld = false)]
    [Description("Deletes a non-default site that has no content nodes.")]
    public async Task<McpDeleteResult> DeleteSite(Guid siteId, CancellationToken ct = default)
    {
        await CatalogMcpHelpers.RequireSystemAdminAsync(_caller, _grants, ct);
        await CatalogMcpHelpers.CheckGuardsAsync(_guards, new CatalogOperation("delete_site", null, siteId), _caller, ct);
        var (success, error) = await _sites.DeleteAsync(siteId, ct);
        if (!success)
            throw new McpException(error ?? "The site could not be deleted.");
        return new McpDeleteResult(true);
    }

    [McpServerTool(Name = "set_site_hostnames", Destructive = false, OpenWorld = false)]
    [Description("Replaces a site's host names (first is primary).")]
    public async Task<McpSiteInfo> SetSiteHostnames(
        Guid siteId,
        string[] hostnames,
        CancellationToken ct = default)
    {
        await CatalogMcpHelpers.RequireSystemAdminAsync(_caller, _grants, ct);
        if (await _sites.GetAsync(siteId, ct) == null)
            throw new McpException($"No site found with id '{siteId}'.");
        await CatalogMcpHelpers.CheckGuardsAsync(_guards, new CatalogOperation("set_site_hostnames", null, siteId), _caller, ct);
        await _sites.EnsureSitesAsync([new SiteDefinition(siteId, null, hostnames ?? [], "mcp")], ct);
        var updated = await _sites.GetAsync(siteId, ct) ?? throw new McpException($"No site found with id '{siteId}'.");
        return ToInfo(updated);
    }

    [McpServerTool(Name = "set_default_site", Destructive = false, OpenWorld = false)]
    [Description("Makes the given site the default site.")]
    public async Task<McpSiteInfo> SetDefaultSite(Guid siteId, CancellationToken ct = default)
    {
        await CatalogMcpHelpers.RequireSystemAdminAsync(_caller, _grants, ct);
        await CatalogMcpHelpers.CheckGuardsAsync(_guards, new CatalogOperation("set_default_site", null, siteId), _caller, ct);
        if (!await _sites.SetDefaultAsync(siteId, ct))
            throw new McpException($"No site found with id '{siteId}'.");
        var updated = await _sites.GetAsync(siteId, ct) ?? throw new McpException($"No site found with id '{siteId}'.");
        return ToInfo(updated);
    }

    private McpSiteInfo ToInfo(SiteInfo s)
        => new(s.Id, s.Name, s.IsDefault, s.Id == _siteContext.SiteId, s.Hostnames, s.DefaultPageLayoutNodeId,
            s.Cultures?.Select(c => new McpSiteCulture(c.Culture, c.IsDefault, c.IsPublic)).ToList());
}
