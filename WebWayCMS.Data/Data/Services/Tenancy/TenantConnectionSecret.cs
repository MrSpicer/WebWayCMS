using System.Security.Cryptography;

using Microsoft.AspNetCore.DataProtection;

namespace WebWayCMS.Data.Services.Tenancy;

/// <summary>Protects tenant connection strings stored in the catalog (purpose <c>WebWayCMS.TenantConnections</c>).</summary>
public static class TenantConnectionSecret
{
    public const string ProtectorPurpose = "WebWayCMS.TenantConnections";

    public static string Protect(IDataProtectionProvider? provider, string value)
        => provider == null ? value : provider.CreateProtector(ProtectorPurpose).Protect(value);

    /// <summary>Unprotects a stored value; a legacy plaintext value is returned unchanged.</summary>
    public static string Unprotect(IDataProtectionProvider? provider, string value)
    {
        if (provider == null)
            return value;
        try
        {
            return provider.CreateProtector(ProtectorPurpose).Unprotect(value);
        }
        catch (CryptographicException)
        {
            return value;
        }
    }
}
