namespace WebWayCMS.Data.Services.Settings;

/// <summary>The per-tenant/site settings a host may store, plus those modules register. A key outside the list is refused on write.</summary>
public static class SiteSettingKeys
{
    private static readonly HashSet<string> Exact = new(StringComparer.OrdinalIgnoreCase)
    {
        "PublicUrl:BaseUrl",
        "Smtp:Host", "Smtp:Port", "Smtp:EnableSsl", "Smtp:UserName", "Smtp:Password",
        "Smtp:FromAddress", "Smtp:FromName",
        "CKEditor:LicenseKey",
        "Csp:Enabled", "Csp:ReportOnly",
        "Media:MaxUploadBytes", "Media:AllowedContentTypes",
        "Identity:AllowRegistration",
        "Mcp:Enabled",
        "Robots:Disallow", "Robots:ExtraDisallow"
    };

    private static readonly string[] Prefixes = ["Csp:Directives:"];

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
