using System.Diagnostics.CodeAnalysis;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

using Serilog;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Services.ContentTypes;
using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Data.Services.Tenancy;

namespace WebWayCMS.Startup;

/// <summary>
/// Clears the site of nodes whose content type is tenant-scoped: a host type that opted into
/// <see cref="ContentTypeScope.Tenant"/> after its rows were created gets one tenant-wide copy instead of one per site. Runs
/// in the database of every tenant this host serves. The other way round, items with no site of a type that is per site, can't
/// be repaired (nothing says whose they are) and are reported.
/// </summary>
[ExcludeFromCodeCoverage]
internal static class CmsTenantScopedContentRepair
{
    internal static IHost RepairTenantScopedContent(this IHost app, bool throwOnError = false)
    {
        if (CmsStartupHelpers.IsSkipped("WEBWAYCMS_SKIP_MIGRATIONS"))
            return app;

        var logger = Log.ForContext(typeof(CmsTenantScopedContentRepair));
        var sites = app.Services.GetRequiredService<ISiteRegistry>();
        var tenancy = app.Services.GetRequiredService<IOptions<TenancyOptions>>().Value;
        foreach (var tenantId in sites.TenantsToRun(tenancy))
        {
            // Another tenant's failure must not stop the host.
            var stops = throwOnError && tenantId == TenantDefaults.DefaultTenantId;
            using var tenant = TenantOverrideScope.Use(tenantId);
            app.RunWithNoSite(stops, ex => logger.Error(ex, "An error occurred repairing tenant-scoped content of tenant {TenantId}.", tenantId),
                services => Repair(services, tenantId, logger));
        }
        return app;
    }

    private static void Repair(IServiceProvider services, Guid tenantId, ILogger logger)
    {
        var registry = services.GetRequiredService<IContentTypeRegistry>();
        var tenantTypes = registry.All.Where(d => d.Scope == ContentTypeScope.Tenant).Select(d => d.Key).ToList();
        var siteTypes = registry.All.Where(d => d.Scope == ContentTypeScope.Site).Select(d => d.Key).ToList();
        var context = services.GetRequiredService<CmsDbContext>();
        var all = context.Set<Data.Models.ContentNode>().IgnoreQueryFilters([CmsQueryFilters.Site]);

        foreach (var shared in all.Where(n => n.SiteId == null && siteTypes.Contains(n.ContentTypeKey))
                     .GroupBy(n => n.ContentTypeKey).Select(g => new { Type = g.Key, Count = g.Count() }).ToList())
            logger.Warning("{Count} item(s) of content type '{ContentType}' in tenant {TenantId} belong to no site, but the type is per site: every site of the tenant shows them. Was the type tenant-scoped before?",
                shared.Count, shared.Type, tenantId);

        var nodes = all.Where(n => n.SiteId != null && tenantTypes.Contains(n.ContentTypeKey)).ToList();
        if (nodes.Count == 0)
            return;
        foreach (var node in nodes)
            node.SiteId = null;
        context.SaveChanges();
        logger.Information("Cleared the site of {Count} node(s) of tenant {TenantId} whose content type is tenant-scoped.", nodes.Count, tenantId);
    }
}
