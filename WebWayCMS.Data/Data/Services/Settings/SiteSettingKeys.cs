namespace WebWayCMS.Data.Services.Settings;

/// <summary>The per-tenant/site settings a host may store, plus those modules register. A key outside the list is refused on write.</summary>
public static class SiteSettingKeys
{
    /// <summary>
    /// The mark in a disabled tenant's own database, for the isolated hosts, which read nothing else. Written by the tenant
    /// mirror only: it is not a setting anyone may store.
    /// </summary>
    public const string TenantDisabled = "Tenancy:Disabled";

    private static readonly HashSet<string> Exact = new(StringComparer.OrdinalIgnoreCase)
    {
        "PublicUrl:BaseUrl", "PublicUrl:AdminBaseUrl",
        "Smtp:Host", "Smtp:Port", "Smtp:EnableSsl", "Smtp:UserName", "Smtp:Password",
        "Smtp:FromAddress", "Smtp:FromName",
        "CKEditor:LicenseKey",
        "Csp:Enabled", "Csp:ReportOnly",
        "Media:MaxUploadBytes", "Media:AllowedContentTypes",
        "Identity:AllowRegistration",
        "Mcp:Enabled",
        "Robots:Disallow", "Robots:ExtraDisallow",
        "Review:ApprovalTypes"
    };

    private static readonly string[] Prefixes = ["Csp:Directives:"];

    private static readonly string[] SystemAdminPrefixes = ["Smtp:", "PublicUrl:"];

    /// <summary>Keys that are always treated as secrets in a seed file and protected in the database.</summary>
    private static readonly HashSet<string> Secret = new(StringComparer.OrdinalIgnoreCase) { "Smtp:Password" };

    /// <summary>Registers an additional key a module reads per site.</summary>
    public static void Register(string key)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        lock (Exact)
            Exact.Add(key.Trim());
    }

    public static bool IsAllowed(string? key)
        => !string.IsNullOrWhiteSpace(key)
           && (Exact.Contains(key)
               || Prefixes.Any(p => key.StartsWith(p, StringComparison.OrdinalIgnoreCase)));

    /// <summary>
    /// Whether only a system Admin may change the key, for a single site too: it decides where account emails are sent or
    /// where their links lead. Accounts are shared by every site, so whoever controls that receives the password reset of
    /// anyone who asks for one there, a system Admin included.
    /// </summary>
    public static bool RequiresSystemAdmin(string? key)
        => key != null && SystemAdminPrefixes.Any(p => key.Trim().StartsWith(p, StringComparison.OrdinalIgnoreCase));

    public static bool IsSecretKey(string key) => Secret.Contains(key);

    public static IReadOnlyCollection<string> KnownKeys
    {
        get
        {
            lock (Exact)
                return Exact.ToArray();
        }
    }
}
