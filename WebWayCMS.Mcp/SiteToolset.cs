using System.Diagnostics.CodeAnalysis;

using System.ComponentModel;

using ModelContextProtocol.Server;

using ModelContextProtocol;

using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Data.Services.Tenancy;
using WebWayCMS.Data.Services.Themes;
using WebWayCMS.Data.Services.Users;

namespace WebWayCMS.Mcp;

/// <summary>
/// MCP tools to list the sites the caller has a grant on and, for a system Admin, to create, change and delete them.
/// Every content item and route belongs to a site; the other tools act on the current one.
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
    private readonly ITenantService? _tenants;
    private readonly IThemeCatalog? _themes;

    public SiteToolset(
        ISiteService sites,
        ISiteContext siteContext,
        IMcpCaller? caller = null,
        ISiteGrantService? grants = null,
        ISiteRegistry? registry = null,
        IEnumerable<ICatalogGuard>? guards = null,
        ITenantService? tenants = null,
        IThemeCatalog? themes = null)
    {
        _sites = sites ?? throw new ArgumentNullException(nameof(sites));
        _siteContext = siteContext ?? throw new ArgumentNullException(nameof(siteContext));
        _caller = caller;
        _grants = grants;
        _registry = registry;
        _guards = guards;
        _tenants = tenants;
        _themes = themes;
    }

    [McpServerTool(Name = "list_sites", ReadOnly = true, OpenWorld = false)]
    [Description("Lists the CMS's sites (the default first) with their host names, marking the current site: the one every other tool reads and writes.")]
    public async Task<IReadOnlyList<McpSiteInfo>> ListSites(CancellationToken ct = default)
        => (await VisibleSitesAsync(ct)).Select(ToInfo).ToList();

    private async Task<List<SiteInfo>> VisibleSitesAsync(CancellationToken ct)
    {
        var sites = await _sites.ListAsync(ct);
        if (_caller?.User != null && _grants != null && _registry != null)
        {
            var visible = await _grants.VisibleSiteIdsAsync(
                _caller.User, sites.Select(s => s.Id).ToList(), id => _registry.TenantOfSite(id), ct);
            var visibleSet = visible.ToHashSet();
            return sites.Where(s => visibleSet.Contains(s.Id)).ToList();
        }
        return sites.ToList();
    }

    [McpServerTool(Name = "list_themes", ReadOnly = true, OpenWorld = false)]
    [Description("Lists the installed themes with their supported sides and the sites that use each as public or admin theme.")]
    public async Task<IReadOnlyList<McpThemeInfo>> ListThemes(CancellationToken ct = default)
    {
        var sites = await VisibleSitesAsync(ct);
        var themes = _themes?.Themes ?? [];
        return themes
            .Select(theme => new McpThemeInfo(
                theme.Name,
                theme.Title,
                theme.Manifest.Supports,
                sites
                    .Where(s => string.Equals(s.PublicTheme, theme.Name, StringComparison.OrdinalIgnoreCase)
                                || string.Equals(s.AdminTheme, theme.Name, StringComparison.OrdinalIgnoreCase))
                    .Select(s => new McpThemeSite(
                        s.Id, s.Name,
                        string.Equals(s.PublicTheme, theme.Name, StringComparison.OrdinalIgnoreCase),
                        string.Equals(s.AdminTheme, theme.Name, StringComparison.OrdinalIgnoreCase)))
                    .ToList()))
            .ToList();
    }

    [McpServerTool(Name = "create_site", Destructive = false, OpenWorld = false)]
    [Description("Creates a non-default site in a tenant with its host names and languages. It gets its Home and admin pages at once.")]
    public async Task<McpSiteInfo> CreateSite(
        string name,
        string[]? hostnames = null,
        string[]? cultures = null,
        Guid? tenantId = null,
        [Description("What each host name serves, in the same order: Public (never the admin, sign-in or MCP), Admin or Both. Omitted: a name keeps its kind, and a new one is Public when any site limits its admin to certain names, else Both.")] string[]? hostnameKinds = null,
        CancellationToken ct = default)
    {
        await CatalogMcpHelpers.RequireSystemAdminAsync(_caller, _grants, ct);
        if (string.IsNullOrWhiteSpace(name))
            throw new McpException("A site name is required.");
        if (tenantId is { } tenant && _tenants != null && await _tenants.GetAsync(tenant, ct) == null)
            throw new McpException($"No tenant found with id '{tenant}'.");
        var kinds = ResolveKinds(hostnames ?? [], hostnameKinds, null);
        await CatalogMcpHelpers.CheckGuardsAsync(_guards, new CatalogOperation("create_site", tenantId), _caller, ct);
        var definition = new SiteDefinition(Guid.NewGuid(), name.Trim(), hostnames ?? [], "mcp")
        {
            TenantId = tenantId,
            HostnameKinds = kinds,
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
        [Description("What each host name serves, in the same order: Public (never the admin, sign-in or MCP), Admin or Both. Omitted: a name keeps its kind, and a new one is Public when any site limits its admin to certain names, else Both.")] string[]? hostnameKinds = null,
        CancellationToken ct = default)
    {
        await CatalogMcpHelpers.RequireSystemAdminAsync(_caller, _grants, ct);
        var existing = await _sites.GetAsync(siteId, ct) ?? throw new McpException($"No site found with id '{siteId}'.");
        if (hostnameKinds != null && hostnames == null)
            throw new McpException("hostnameKinds needs the hostnames it describes.");
        // The declaration below replaces the host names, so the ones that don't change are declared as they are.
        var names = hostnames ?? existing.Hostnames;
        var kinds = ResolveKinds(names, hostnameKinds, existing);
        await CatalogMcpHelpers.CheckGuardsAsync(_guards, new CatalogOperation("update_site", null, siteId), _caller, ct);
        if (name != null && hostnames == null && cultures == null)
        {
            if (!await _sites.RenameAsync(siteId, name, ct))
                throw new McpException("The site could not be renamed.");
        }
        else
        {
            var definition = new SiteDefinition(siteId, name, names, "mcp")
            {
                HostnameKinds = kinds,
                Cultures = cultures == null ? [] : cultures.Select((c, i) => new SiteCultureDefinition(c, i == 0)).ToList()
            };
            await _sites.EnsureSitesAsync([definition], ct);
        }
        var updated = await _sites.GetAsync(siteId, ct) ?? throw new McpException($"No site found with id '{siteId}'.");
        return ToInfo(updated);
    }

    [McpServerTool(Name = "delete_site", Destructive = true, OpenWorld = false)]
    [Description("Deletes a non-default site. Refused while the site has content, which every site has (its seeded pages), unless deleteContent is true.")]
    public async Task<McpDeleteResult> DeleteSite(
        Guid siteId,
        [Description("Also deletes everything in the site, with its history. This can't be undone.")] bool deleteContent = false,
        CancellationToken ct = default)
    {
        await CatalogMcpHelpers.RequireSystemAdminAsync(_caller, _grants, ct);
        await CatalogMcpHelpers.CheckGuardsAsync(_guards, new CatalogOperation("delete_site", null, siteId), _caller, ct);
        var (success, error) = await _sites.DeleteAsync(siteId, deleteContent, ct);
        if (!success)
            throw new McpException(error ?? "The site could not be deleted.");
        return new McpDeleteResult(true);
    }

    [McpServerTool(Name = "set_site_hostnames", Destructive = false, OpenWorld = false)]
    [Description("Replaces a site's host names (first is primary). A name that stays keeps what it serves.")]
    public async Task<McpSiteInfo> SetSiteHostnames(
        Guid siteId,
        string[] hostnames,
        [Description("What each host name serves, in the same order: Public (never the admin, sign-in or MCP), Admin or Both. Omitted: a name keeps its kind, and a new one is Public when any site limits its admin to certain names, else Both.")] string[]? hostnameKinds = null,
        CancellationToken ct = default)
    {
        await CatalogMcpHelpers.RequireSystemAdminAsync(_caller, _grants, ct);
        var existing = await _sites.GetAsync(siteId, ct) ?? throw new McpException($"No site found with id '{siteId}'.");
        var kinds = ResolveKinds(hostnames ?? [], hostnameKinds, existing);
        await CatalogMcpHelpers.CheckGuardsAsync(_guards, new CatalogOperation("set_site_hostnames", null, siteId), _caller, ct);
        await _sites.EnsureSitesAsync([new SiteDefinition(siteId, null, hostnames ?? [], "mcp") { HostnameKinds = kinds }], ct);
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


    [McpServerTool(Name = "set_site_themes", Destructive = false, OpenWorld = false)]
    [Description("Sets a site's public and admin themes. Omitted (null) keeps the current value; an empty string clears it.")]
    public async Task<McpSiteInfo> SetSiteThemes(
        Guid siteId,
        string? publicTheme = null,
        string? adminTheme = null,
        CancellationToken ct = default)
    {
        await CatalogMcpHelpers.RequireSystemAdminAsync(_caller, _grants, ct);
        var existing = await _sites.GetAsync(siteId, ct) ?? throw new McpException($"No site found with id '{siteId}'.");
        await CatalogMcpHelpers.CheckGuardsAsync(_guards, new CatalogOperation("set_site_themes", null, siteId), _caller, ct);
        var (success, error) = await _sites.SetThemesAsync(
            siteId,
            publicTheme ?? existing.PublicTheme,
            adminTheme ?? existing.AdminTheme,
            ct);
        if (!success)
            throw new McpException(error ?? "The site's themes could not be set.");
        var updated = await _sites.GetAsync(siteId, ct) ?? throw new McpException($"No site found with id '{siteId}'.");
        return ToInfo(updated);
    }

    private McpSiteInfo ToInfo(SiteInfo s)
        => new(s.Id, s.Name, s.IsDefault, s.Id == _siteContext.SiteId, s.Hostnames, s.DefaultPageLayoutNodeId,
            s.Cultures?.Select(c => new McpSiteCulture(c.Culture, c.IsDefault, c.IsPublic)).ToList(), KindNames(s),
            s.PublicTheme, s.AdminTheme);

    private static Dictionary<string, string>? KindNames(SiteInfo s)
        => s.HostnameKinds?.ToDictionary(k => k.Key, k => k.Value.ToString());

    private IReadOnlyDictionary<string, SiteHostnameKind> ResolveKinds(IReadOnlyList<string> hostnames, string[]? requested, SiteInfo? site)
    {
        var existing = site?.HostnameKinds ?? new Dictionary<string, SiteHostnameKind>();
        var inUse = _registry?.UsesHostnameKinds == true || existing.Values.Any(k => k != SiteHostnameKind.Both);
        var (kinds, error) = SiteHostnameKinds.Resolve(hostnames, requested, existing, inUse);
        return error == null ? kinds : throw new McpException(error);
    }
}
