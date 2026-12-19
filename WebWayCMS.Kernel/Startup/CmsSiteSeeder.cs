using System.Diagnostics.CodeAnalysis;

using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;

using Serilog;

using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Services.ContentSeeding;

namespace WebWayCMS.Startup;

/// <summary>
/// Ensures the default site exists (both modes), right after the migrations and before anything writes a node or a
/// route: from the content seed's <c>site</c> block when one is declared (and seeding is on), else generated.
/// </summary>
[ExcludeFromCodeCoverage]
internal static class CmsSiteSeeder
{
    internal static WebApplication EnsureDefaultSite(this WebApplication app, bool throwOnError = false)
    {
        if (CmsStartupHelpers.IsSkipped("WEBWAYCMS_SKIP_DEFAULTSITE"))
        {
            Log.ForContext(typeof(CmsSiteSeeder)).Information("Skipping the default site step due to WEBWAYCMS_SKIP_DEFAULTSITE=true");
            return app;
        }

        using var scope = app.Services.CreateScope();
        var services = scope.ServiceProvider;
        var logger = Log.ForContext(typeof(CmsSiteSeeder));

        try
        {
            var declared = CmsStartupHelpers.IsSkipped("WEBWAYCMS_SKIP_CONTENTSEED")
                ? []
                : services.GetRequiredService<ContentSeedSiteReader>().ReadDeclaredSites();
            var siteId = services.GetRequiredService<ISiteService>().EnsureDefaultSiteAsync(declared).GetAwaiter().GetResult();
            logger.Information("The default site is {SiteId}.", siteId);
        }
        catch (Exception ex)
        {
            logger.Error(ex, "An error occurred ensuring the default site.");
            if (throwOnError)
            {
                throw;
            }
        }

        return app;
    }
}
