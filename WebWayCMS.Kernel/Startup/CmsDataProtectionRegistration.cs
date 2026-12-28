using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography.X509Certificates;

using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Services.Tenancy;

namespace WebWayCMS.Startup;

[ExcludeFromCodeCoverage]
internal static class CmsDataProtectionRegistration
{
    /// <summary>
    /// Persists the Data Protection key ring to the CMS database under one application name (both modes), so every
    /// host on the database shares cookies, antiforgery tokens and emailed account tokens. See
    /// <see cref="CmsDataProtectionOptions"/>. An isolated host uses each tenant's own ring. An invalid section fails startup (<c>ValidateOnStart</c>).
    /// </summary>
    internal static void ConfigureDataProtection(IServiceCollection services, IConfiguration configuration)
    {
        var section = configuration.GetSection(CmsDataProtectionOptions.SectionName);
        services.AddOptions<CmsDataProtectionOptions>()
            .Bind(section)
            .Validate(o => !string.IsNullOrWhiteSpace(o.ApplicationName), $"'{CmsDataProtectionOptions.SectionName}:ApplicationName' must not be empty.")
            .Validate(o => o.Certificates.TrueForAll(c => !string.IsNullOrWhiteSpace(c.Path)),
                $"'{CmsDataProtectionOptions.SectionName}:Certificates' entries need a Path.")
            .ValidateOnStart();

        var options = section.Get<CmsDataProtectionOptions>() ?? new CmsDataProtectionOptions();
        if (!options.PersistToDatabase || !options.IsValid())
            return;

        var tenancy = configuration.GetSection(WebWayCMS.TenancyOptions.SectionName).Get<WebWayCMS.TenancyOptions>();
        if (tenancy is { IsIsolated: true })
        {
            // Each tenant's own ring; the framework's key manager, which starts with the host, gets the first one's.
            services.AddSingleton<IDataProtectionProvider, IsolatedDataProtectionProvider>();
            services.AddDataProtection()
                .SetApplicationName(TenantDataProtection.ApplicationName(tenancy.Tenants[0].TenantId))
                .PersistKeysToDbContext<CatalogDbContext>();
            return;
        }
        var dataProtection = services.AddDataProtection()
            .SetApplicationName(options.ApplicationName);
        if (options.Certificates.Count > 0)
        {
            // The first protects new keys; the others still read the keys they protected before it.
            var certificates = options.Certificates
                .Select(c => X509CertificateLoader.LoadPkcs12FromFile(c.Path, c.Password)).ToArray();
            dataProtection.ProtectKeysWithCertificate(certificates[0]).UnprotectKeysWithAnyCertificate(certificates);
        }
        services.AddOptions<KeyManagementOptions>().Configure<IServiceProvider, ILoggerFactory>(
            (keys, provider, loggers) => keys.XmlRepository = new CmsKeyRepository(provider, loggers));
    }
}
