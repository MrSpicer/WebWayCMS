using System.Diagnostics.CodeAnalysis;

using Microsoft.AspNetCore.Builder;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

using Serilog;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Services.ContentTypes;
using WebWayCMS.Data.Services.Sites;

namespace WebWayCMS.Startup;

/// <summary>
/// Clears the site of nodes whose content type is tenant-scoped: a host type that opted into
/// <see cref="ContentTypeScope.Tenant"/> after its rows were created gets one tenant-wide copy instead of one per site.
/// </summary>
[ExcludeFromCodeCoverage]
internal static class CmsTenantScopedContentRepair
{
    internal static WebApplication RepairTenantScopedContent(this WebApplication app, bool throwOnError = false)
    {
        if (CmsStartupHelpers.IsSkipped("WEBWAYCMS_SKIP_MIGRATIONS"))
            return app;

        var logger = Log.ForContext(typeof(CmsTenantScopedContentRepair));
        app.RunWithNoSite(throwOnError, ex => logger.Error(ex, "An error occurred repairing tenant-scoped content."), services =>
        {
            var registry = services.GetRequiredService<IContentTypeRegistry>();
            var tenantTypes = registry.All.Where(d => d.Scope == ContentTypeScope.Tenant)
                .Select(d => d.Key).ToList();
            if (tenantTypes.Count == 0)
                return;

            var context = services.GetRequiredService<CmsDbContext>();
            var nodes = context.Set<Data.Models.ContentNode>()
                .IgnoreQueryFilters([CmsQueryFilters.Site])
                .Where(n => n.SiteId != null && tenantTypes.Contains(n.ContentTypeKey))
                .ToList();
            if (nodes.Count == 0)
                return;

            foreach (var node in nodes)
                node.SiteId = null;
            context.SaveChanges();
            logger.Information("Cleared the site of {Count} node(s) whose content type is tenant-scoped.", nodes.Count);
        });
        return app;
    }
}
