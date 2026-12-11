using System.Diagnostics.CodeAnalysis;

using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

using WebWayCMS.Controllers.Admin;
using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Services.ContentSeeding;

namespace WebWayCMS.Startup;

/// <summary>
/// Sites (both modes): the registry, the current site (every scope resolves the default site; <c>TryAdd</c>, so a host
/// can resolve sites its own way), the site service, and the content seed sources, which the boot site step reads for
/// the seed's <c>site</c> block (the content seeder itself is admin-only).
/// </summary>
[ExcludeFromCodeCoverage]
internal static class CmsSiteRegistration
{
    internal static void ConfigureSites(IServiceCollection services, IConfiguration configuration)
    {
        services.TryAddSingleton<ISiteRegistry, SiteRegistry>();
        services.TryAddScoped<ISiteContext, DefaultSiteContext>();
        services.AddScoped<ISiteService, SiteService>();

        services.Configure<ContentSeedOptions>(configuration.GetSection(ContentSeedOptions.SectionName));
        // The admin assembly ships the CMS's own pages (Home, Dashboard, Users, Roles) as embedded seed content.
        services.AddScoped<IContentSeedSourceProvider>(sp => new AssemblyContentSeedSourceProvider(
            CmsStartupHelpers.SeedAssemblies(sp, typeof(AdminContentController).Assembly).Concat(sp.GetService<CmsContentSeedCatalog>()?.Assemblies ?? []).Distinct(),
            sp.GetRequiredService<IOptions<ContentSeedOptions>>()));
        services.AddScoped<IContentSeedSourceProvider>(sp => new FileContentSeedSourceProvider(
            sp.GetRequiredService<IWebHostEnvironment>(),
            sp.GetRequiredService<IOptions<ContentSeedOptions>>(),
            sp.GetService<CmsContentSeedCatalog>()?.Files ?? []));
        services.AddScoped<ContentSeedSiteReader>();
    }
}
