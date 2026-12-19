using System.Diagnostics.CodeAnalysis;

using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;

using Serilog;

using WebWayCMS.Services.ContentSeeding;

namespace WebWayCMS.Startup;

[ExcludeFromCodeCoverage]
internal static class CmsContentSeedRunner
{
    internal static WebApplication EnsureJsonContentSeeded(this WebApplication app, bool throwOnError = false)
    {
        if (CmsStartupHelpers.IsSkipped("WEBWAYCMS_SKIP_CONTENTSEED"))
        {
            Log.ForContext(typeof(CmsContentSeedRunner)).Information("Skipping JSON content seeding due to WEBWAYCMS_SKIP_CONTENTSEED=true");
            return app;
        }

        app.ForEachSite(throwOnError,
            ex => Log.ForContext(typeof(CmsContentSeedRunner)).Error(ex, "An error occurred seeding JSON content."),
            services => services.GetRequiredService<IJsonContentSeeder>().SeedAsync().GetAwaiter().GetResult());

        return app;
    }
}
