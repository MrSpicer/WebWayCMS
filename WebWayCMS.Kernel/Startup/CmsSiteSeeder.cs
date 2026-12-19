using System.Diagnostics.CodeAnalysis;

using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;

using Serilog;

using Microsoft.EntityFrameworkCore;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Data.Services.Tenancy;
using Microsoft.Extensions.Configuration;

using WebWayCMS.Data.Services.Tenancy;
using WebWayCMS.Services.ContentSeeding;

namespace WebWayCMS.Startup;

/// <summary>
/// Ensures the sites exist (both modes), right after the migrations and before anything writes a node or a route: those
/// the content seed's <c>site</c> blocks declare (when seeding is on), else one generated default site.
/// </summary>
[ExcludeFromCodeCoverage]
internal static class CmsSiteSeeder
{
    internal static WebApplication EnsureSites(this WebApplication app, bool throwOnError = false)
    {
        if (CmsStartupHelpers.IsSkipped("WEBWAYCMS_SKIP_DEFAULTSITE"))
        {
            Log.ForContext(typeof(CmsSiteSeeder)).Information("Skipping the sites step due to WEBWAYCMS_SKIP_DEFAULTSITE=true");
            return app;
        }

        using var site = app.Services.GetRequiredService<ISiteScope>().UseNoSite();
        using var scope = app.Services.CreateScope();
        var services = scope.ServiceProvider;
        var logger = Log.ForContext(typeof(CmsSiteSeeder));

        try
        {
            if (services.GetService<CatalogDbContext>() is { } catalog)
            {
                if (!catalog.Tenants.Any(t => t.IsDefault))
                {
                    catalog.Tenants.Add(new TenantDTO
                    {
                        Id = TenantDefaults.DefaultTenantId,
                        Name = "Default tenant",
                        IsDefault = true,
                        State = TenantState.Active,
                        CreatedUtc = DateTime.UtcNow
                    });
                    catalog.SaveChanges();
                }
                var orphaned = catalog.Sites.Where(s => s.TenantId == Guid.Empty).ToList();
                if (orphaned.Count > 0)
                {
                    foreach (var orphan in orphaned)
                        orphan.TenantId = catalog.Tenants.Where(t => t.IsDefault).Select(t => t.Id).First();
                    catalog.SaveChanges();
                }
            }

            if (!CmsStartupHelpers.IsSkipped("WEBWAYCMS_SKIP_CONTENTSEED"))
            {
                var declaredTenants = services.GetRequiredService<ContentSeedSiteReader>().ReadDeclaredTenants();
                if (declaredTenants.Count > 0)
                {
                    var configuration = services.GetRequiredService<IConfiguration>();
                    var tenants = services.GetRequiredService<ITenantService>();
                    foreach (var declaredTenant in declaredTenants)
                    {
                        var connection = declaredTenant.ConnectionStringReference is { Length: > 0 } reference
                            ? configuration[reference]
                            : null;
                        tenants.EnsureAsync(declaredTenant.Id, declaredTenant.Name ?? "Tenant", connection)
                            .GetAwaiter().GetResult();
                    }
                }
            }
            var declared = CmsStartupHelpers.IsSkipped("WEBWAYCMS_SKIP_CONTENTSEED")
                ? []
                : services.GetRequiredService<ContentSeedSiteReader>().ReadDeclaredSites();
            var siteId = services.GetRequiredService<ISiteService>().EnsureSitesAsync(declared).GetAwaiter().GetResult();
            logger.Information("The default site is {SiteId}; {Count} site(s) in all.", siteId, services.GetRequiredService<ISiteRegistry>().SiteIds.Count);
        }
        catch (Exception ex)
        {
            logger.Error(ex, "An error occurred ensuring the sites.");
            if (throwOnError)
            {
                throw;
            }
        }

        return app;
    }
}
