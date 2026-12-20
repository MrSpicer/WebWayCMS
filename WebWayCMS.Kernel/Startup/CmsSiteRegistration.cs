using System.Diagnostics.CodeAnalysis;

using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Services.ContentSeeding;

namespace WebWayCMS.Startup;

/// <summary>
/// Sites (both modes): the registry, the host name resolver, the scope for work outside a request, the current site
/// (<c>TryAdd</c>, so a host can resolve sites its own way; a replacement is a singleton too), the site service, and the content seed sources, which the boot site step reads for
/// the seed's <c>site</c> blocks.
/// </summary>
[ExcludeFromCodeCoverage]
internal static class CmsSiteRegistration
{
    internal static void ConfigureSites(IServiceCollection services, IConfiguration configuration)
    {
        var isolated = string.Equals(
            configuration.GetSection(WebWayCMS.TenancyOptions.SectionName).Get<WebWayCMS.TenancyOptions>()?.Mode,
            "Isolated", StringComparison.OrdinalIgnoreCase);
        if (isolated)
            services.TryAddSingleton<ISiteRegistry, IsolatedSiteRegistry>();
        else
            services.TryAddSingleton<ISiteRegistry, SiteRegistry>();
        services.Configure<SiteOptions>(configuration.GetSection(SiteOptions.SectionName));
        services.Configure<WebWayCMS.TenancyOptions>(configuration.GetSection(WebWayCMS.TenancyOptions.SectionName));
        services.AddHttpContextAccessor();
        services.TryAddSingleton<ISiteScope, SiteScope>();
        services.TryAddSingleton<ISiteResolver, SiteResolver>();
        services.TryAddSingleton<ISiteContext, HostSiteContext>();
        services.AddScoped<ISiteService>(sp =>
        {
            var catalog = sp.GetService<WebWayCMS.Data.DbContexts.CatalogDbContext>();
            var cms = sp.GetService<WebWayCMS.Data.DbContexts.CmsDbContext>();
            Microsoft.EntityFrameworkCore.DbContext context = (Microsoft.EntityFrameworkCore.DbContext?)catalog
                ?? cms ?? throw new InvalidOperationException("No database context is registered for sites.");
            return new SiteService(context, sp.GetRequiredService<ISiteRegistry>(), cms, sp.GetService<WebWayCMS.Data.Services.Settings.ISiteSettings>(), sp.GetService<WebWayCMS.Data.Services.Tenancy.ITenantMirror>(),
                sp.GetRequiredService<IServiceScopeFactory>());
        });

        services.Configure<ContentSeedOptions>(configuration.GetSection(ContentSeedOptions.SectionName));
        // The kernel ships Home as embedded seed content; modules and the host add their own assemblies.
        services.AddScoped<IContentSeedSourceProvider>(sp => new AssemblyContentSeedSourceProvider(
            CmsStartupHelpers.SeedAssemblies(sp, typeof(CmsSiteRegistration).Assembly).Concat(sp.GetService<CmsContentSeedCatalog>()?.Assemblies ?? []).Distinct(),
            sp.GetRequiredService<IOptions<ContentSeedOptions>>()));
        services.AddScoped<IContentSeedSourceProvider>(sp => new FileContentSeedSourceProvider(
            sp.GetRequiredService<IWebHostEnvironment>(),
            sp.GetRequiredService<IOptions<ContentSeedOptions>>(),
            sp.GetService<CmsContentSeedCatalog>()?.Files ?? []));
        services.AddScoped<ContentSeedSiteReader>();
    }
}
