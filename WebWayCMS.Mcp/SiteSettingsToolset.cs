using System.Diagnostics.CodeAnalysis;

using System.ComponentModel;

using ModelContextProtocol;
using ModelContextProtocol.Server;

using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Settings;
using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Data.Services.Tenancy;
using WebWayCMS.Data.Services.Users;

namespace WebWayCMS.Mcp;

/// <summary>MCP tools for layered per-site/tenant settings; secrets are write-only.</summary>
[McpServerToolType]
[ExcludeFromCodeCoverage]
public sealed class SiteSettingsToolset
{
    private readonly ISiteSettings _settings;
    private readonly ISiteContext _siteContext;
    private readonly ISiteRegistry _sites;
    private readonly IMcpCaller _caller;
    private readonly ISiteGrantService? _grants;
    private readonly ITenantContext _tenantContext;
    private readonly IEnumerable<ICatalogGuard>? _guards;

    public SiteSettingsToolset(
        ISiteSettings settings,
        ISiteContext siteContext,
        ISiteRegistry sites,
        IMcpCaller caller,
        ITenantContext tenantContext,
        ISiteGrantService? grants = null,
        IEnumerable<ICatalogGuard>? guards = null)
    {
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        _siteContext = siteContext ?? throw new ArgumentNullException(nameof(siteContext));
        _sites = sites ?? throw new ArgumentNullException(nameof(sites));
        _caller = caller ?? throw new ArgumentNullException(nameof(caller));
        _tenantContext = tenantContext ?? throw new ArgumentNullException(nameof(tenantContext));
        _grants = grants;
        _guards = guards;
    }

    [McpServerTool(Name = "get_site_settings", ReadOnly = true, OpenWorld = false)]
    [Description("Lists the known settings for a site or tenant. Secret values are never returned; isSet says whether one is stored.")]
    public async Task<IReadOnlyList<SiteSettingView>> GetSiteSettings(
        [Description("Site or Tenant (default Site).")] string? scope = null,
        [Description("The site or tenant id (omitted: the current one).")] Guid? scopeId = null,
        CancellationToken ct = default)
    {
        var (settingScope, target, tenant) = await AuthorizeAsync(scope, scopeId, write: false, ct);
        return await _settings.ListAsync(settingScope, target, ct);
    }

    [McpServerTool(Name = "set_site_setting", Destructive = false, OpenWorld = false)]
    [Description("Stores a setting for a site (site Admin) or tenant (system Admin). Smtp and PublicUrl settings always need a system Admin. Secrets are stored protected and are write-only.")]
    public async Task<McpDeleteResult> SetSiteSetting(
        [Description("The configuration key (must be allow-listed).")] string key,
        [Description("The value.")] string value,
        [Description("Whether the value is a secret. Smtp:Password always is.")] bool isSecret = false,
        [Description("Site or Tenant (default Site).")] string? scope = null,
        [Description("The site or tenant id (omitted: the current one).")] Guid? scopeId = null,
        CancellationToken ct = default)
    {
        var (settingScope, target, _) = await AuthorizeAsync(scope, scopeId, write: true, ct);
        if (SiteSettingKeys.RequiresSystemAdmin(key))
            await CatalogMcpHelpers.RequireSystemAdminAsync(_caller, _grants, ct);
        await CatalogMcpHelpers.CheckGuardsAsync(_guards, new CatalogOperation("set_site_setting", settingScope == SiteSettingScope.Tenant ? target : null, settingScope == SiteSettingScope.Site ? target : null), _caller, ct);
        var (success, error) = await _settings.SetAsync(settingScope, target, key, value, isSecret, ct);
        if (!success)
            throw new McpException(error ?? "The setting could not be saved.");
        return new McpDeleteResult(true);
    }

    private async Task<(SiteSettingScope Scope, Guid Target, Guid? Tenant)> AuthorizeAsync(string? scope, Guid? scopeId, bool write, CancellationToken ct)
    {
        if (!CatalogMcpHelpers.TryParseSettingScope(scope, out var settingScope))
            throw new McpException($"Unknown setting scope '{scope}'. Use Site or Tenant.");
        if (settingScope == SiteSettingScope.Site)
        {
            var site = scopeId ?? _siteContext.SiteId ?? throw new McpException("No site is set.");
            var tenant = _sites.TenantOfSite(site) ?? _tenantContext.TenantId;
            await CatalogMcpHelpers.RequireSiteAdminAsync(_caller, _grants, site, tenant, ct);
            return (settingScope, site, tenant);
        }
        var tenantId = scopeId ?? _tenantContext.TenantId ?? throw new McpException("No tenant is set.");
        await CatalogMcpHelpers.RequireSystemAdminAsync(_caller, _grants, ct);
        return (settingScope, tenantId, tenantId);
    }
}
