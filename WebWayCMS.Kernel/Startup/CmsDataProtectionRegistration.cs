using System.Diagnostics.CodeAnalysis;

using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

using WebWayCMS.Data.DbContexts;

namespace WebWayCMS.Startup;

[ExcludeFromCodeCoverage]
internal static class CmsDataProtectionRegistration
{
    /// <summary>
    /// Persists the Data Protection key ring to the CMS database under one application name (both modes), so every
    /// host on the database shares cookies, antiforgery tokens and emailed account tokens. See
    /// <see cref="CmsDataProtectionOptions"/>. An invalid section fails startup (<c>ValidateOnStart</c>).
    /// </summary>
    internal static void ConfigureDataProtection(IServiceCollection services, IConfiguration configuration)
    {
        var section = configuration.GetSection(CmsDataProtectionOptions.SectionName);
        services.AddOptions<CmsDataProtectionOptions>()
            .Bind(section)
            .Validate(o => o.IsValid(), $"'{CmsDataProtectionOptions.SectionName}:ApplicationName' must not be empty.")
            .ValidateOnStart();

        var options = section.Get<CmsDataProtectionOptions>() ?? new CmsDataProtectionOptions();
        if (!options.PersistToDatabase || !options.IsValid())
            return;

        var tenancy = configuration.GetSection(WebWayCMS.TenancyOptions.SectionName).Get<WebWayCMS.TenancyOptions>();
        if (tenancy != null && string.Equals(tenancy.Mode, "Isolated", StringComparison.OrdinalIgnoreCase)
            && tenancy.Tenants.FirstOrDefault(t => t.ConnectionString.Length > 0) is { } served)
        {
            services.AddDataProtection()
                .SetApplicationName($"WebWayCMS:{served.TenantId}")
                .PersistKeysToDbContext<CatalogDbContext>();
            return;
        }
        services.AddDataProtection()
            .SetApplicationName(options.ApplicationName);
        services.AddOptions<KeyManagementOptions>().Configure<IServiceProvider, ILoggerFactory>(
            (keys, provider, loggers) => keys.XmlRepository = new CmsKeyRepository(provider, loggers));
    }
}
