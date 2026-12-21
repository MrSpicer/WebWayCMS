using System.Diagnostics.CodeAnalysis;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

using Serilog;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Services.Tenancy;

namespace WebWayCMS.Startup;

/// <summary>
/// Right after the migrations and before anything uses the key ring: encrypts the keys stored in clear text once the ring
/// has an encryptor, and stops a host that has tenants and no encryptor (<see cref="ITenantSecretPolicy"/>).
/// </summary>
[ExcludeFromCodeCoverage]
internal static class CmsKeyEncryptionStep
{
    internal static void ProtectStoredKeys(this WebApplication app, bool throwOnError)
    {
        if (CmsStartupHelpers.IsSkipped("WEBWAYCMS_SKIP_MIGRATIONS"))
            return;

        var logger = Log.ForContext(typeof(CmsKeyEncryptionStep));
        using var scope = app.Services.CreateScope();
        var catalog = scope.ServiceProvider.GetRequiredService<CatalogDbContext>();
        string? refusal = null;
        try
        {
            if (app.Services.GetRequiredService<ITenantSecretPolicy>().Refusal is { } reason && catalog.Tenants.Any(t => !t.IsDefault))
                refusal = reason;

            var keys = app.Services.GetRequiredService<IOptions<KeyManagementOptions>>().Value;
            if (keys is { XmlRepository: CmsKeyRepository, XmlEncryptor: { } encryptor })
            {
                var encrypted = 0;
                foreach (var key in catalog.DataProtectionKeys.Where(k => k.Xml != null).ToList())
                {
                    if (StoredKeyProtector.Protect(key.Xml!, encryptor) is not { } xml)
                        continue;
                    key.Xml = xml;
                    encrypted++;
                }
                catalog.SaveChanges();
                if (encrypted > 0)
                    logger.Information("Encrypted {Count} Data Protection key(s) that were stored in clear text.", encrypted);
            }
        }
        catch (Exception ex)
        {
            logger.Error(ex, "The stored Data Protection keys could not be checked.");
            if (throwOnError)
                throw;
        }

        // Whatever throwOnError says: this is a configuration the installation must not run with.
        if (refusal != null)
            throw new InvalidOperationException(refusal);
    }
}
