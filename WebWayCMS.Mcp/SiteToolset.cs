using System.ComponentModel;

using ModelContextProtocol.Server;

using WebWayCMS.Data.Services.Sites;

namespace WebWayCMS.Mcp;

/// <summary>
/// Read-only MCP tools for sites. Every content item and route belongs to a site; the tools act on the current site.
/// Sites are created at boot (from the content seed's site block, or generated), never over MCP.
/// </summary>
[McpServerToolType]
public sealed class SiteToolset
{
    private readonly ISiteService _sites;
    private readonly ISiteContext _siteContext;

    public SiteToolset(ISiteService sites, ISiteContext siteContext)
    {
        _sites = sites ?? throw new ArgumentNullException(nameof(sites));
        _siteContext = siteContext ?? throw new ArgumentNullException(nameof(siteContext));
    }

    [McpServerTool(Name = "list_sites", ReadOnly = true, OpenWorld = false)]
    [Description("Lists the CMS's sites (the default first) with their host names, marking the current site: the one every other tool reads and writes.")]
    public async Task<IReadOnlyList<McpSiteInfo>> ListSites(CancellationToken ct = default)
    {
        var current = _siteContext.SiteId;
        var sites = await _sites.ListAsync(ct);
        return sites
            .Select(s => new McpSiteInfo(
                s.Id, s.Name, s.IsDefault, s.Id == current, s.Hostnames, s.DefaultPageLayoutNodeId,
                s.Cultures?.Select(c => new McpSiteCulture(c.Culture, c.IsDefault, c.IsPublic)).ToList()))
            .ToList();
    }
}
