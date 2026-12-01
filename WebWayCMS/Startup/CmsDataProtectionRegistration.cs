using System.Diagnostics.CodeAnalysis;

using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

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

        services.AddDataProtection()
            .SetApplicationName(options.ApplicationName)
            .PersistKeysToDbContext<CmsDbContext>();
    }
}
