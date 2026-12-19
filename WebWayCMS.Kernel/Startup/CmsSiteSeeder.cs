using System.Diagnostics.CodeAnalysis;

using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;

using Serilog;

using WebWayCMS.Data.Services.Sites;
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
