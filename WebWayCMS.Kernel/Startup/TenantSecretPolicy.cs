using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

using WebWayCMS.Data.Services.Tenancy;

namespace WebWayCMS.Startup;

/// <summary>
/// Refuses tenants, outside development, while the key ring lies unencrypted in the database that also holds the
/// connection strings it protects: one stolen backup would then open every tenant's database.
/// </summary>
internal sealed class TenantSecretPolicy : ITenantSecretPolicy
{
    internal const string RefusalMessage =
        "Tenant connection strings can't be stored while the Data Protection keys are unencrypted in the same database. "
        + "Set 'DataProtection:Certificates' (or call ProtectKeysWith…) on every host.";

    private readonly IOptions<KeyManagementOptions> _keys;
    private readonly bool _isDevelopment;

    public TenantSecretPolicy(IOptions<KeyManagementOptions> keys, IHostEnvironment environment)
    {
        _keys = keys ?? throw new ArgumentNullException(nameof(keys));
        _isDevelopment = (environment ?? throw new ArgumentNullException(nameof(environment))).IsDevelopment();
    }

    public string? Refusal
        => !_isDevelopment && _keys.Value is { XmlRepository: CmsKeyRepository, XmlEncryptor: null } ? RefusalMessage : null;

    public void ThrowIfRefused()
    {
        if (Refusal is { } refusal)
            throw new InvalidOperationException(refusal);
    }
}
