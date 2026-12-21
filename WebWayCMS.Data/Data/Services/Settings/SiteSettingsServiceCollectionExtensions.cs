using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace WebWayCMS.Data.Services.Settings;

/// <summary>Registers the per-site settings seam and typed accessors; modules add their own allowed keys.</summary>
public static class SiteSettingsServiceCollectionExtensions
{
    public static IServiceCollection AddSiteSettings(this IServiceCollection services)
    {
        services.TryAddSingleton<SiteSettingCache>();
        services.AddScoped<ISiteSettings>(sp => new SiteSettings(
            (Microsoft.EntityFrameworkCore.DbContext?)sp.GetService<WebWayCMS.Data.DbContexts.CatalogDbContext>()
                ?? sp.GetService<WebWayCMS.Data.DbContexts.CmsDbContext>(),
            sp.GetService<Microsoft.Extensions.Configuration.IConfiguration>(),
            sp.GetService<WebWayCMS.Data.Services.Tenancy.ITenantContext>(),
            sp.GetService<WebWayCMS.Data.Services.Sites.ISiteContext>(),
            sp.GetService<Microsoft.AspNetCore.DataProtection.IDataProtectionProvider>(),
            sp.GetService<WebWayCMS.Data.Services.Tenancy.ITenantMirror>(),
            sp.GetRequiredService<SiteSettingCache>()));
        return services;
    }

    public static IServiceCollection AddSiteSettingKey(this IServiceCollection services, string key)
    {
        SiteSettingKeys.Register(key);
        return services;
    }

    public static IServiceCollection AddSiteOptions<TOptions>(this IServiceCollection services, string sectionName)
        where TOptions : class, new()
        => services.AddScoped<ISiteOptions<TOptions>>(sp => new SiteOptions<TOptions>(
            sp.GetRequiredService<ISiteSettings>(), sectionName));
}
