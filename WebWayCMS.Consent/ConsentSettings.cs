using WebWayCMS.Cookies;
using WebWayCMS.Data.Services.Settings;

namespace WebWayCMS.Consent;

/// <summary>The per-site consent policy version and the registry's configuration for the browser script.</summary>
public static class ConsentSettings
{
    /// <summary>The first-party cookie holding the visitor's choice (per host name).</summary>
    public const string CookieName = "wwc_consent";

    /// <summary>The per-site policy version setting; raising it asks visitors again.</summary>
    public const string PolicyVersionKey = "Consent:PolicyVersion";

    public const string DefaultPolicyVersion = "1";

    /// <summary>The site's policy version, trimmed; empty falls back to <see cref="DefaultPolicyVersion"/>.</summary>
    public static string PolicyVersion(ISiteSettings? settings)
    {
        var value = settings?.Get(PolicyVersionKey)?.Trim();
        return string.IsNullOrEmpty(value) ? DefaultPolicyVersion : value;
    }

    /// <summary>The JavaScript category key for <paramref name="category"/>.</summary>
    public static string CategoryKey(CookieCategory category) => category switch
    {
        CookieCategory.Necessary => "necessary",
        CookieCategory.Preferences => "preferences",
        CookieCategory.Statistics => "statistics",
        _ => "marketing",
    };

    /// <summary>The JSON placed in the widgets' <c>data-cms-consent-config</c> attribute.</summary>
    public static string ConfigurationJson(ICookieRegistry? registry, string version)
        => System.Text.Json.JsonSerializer.Serialize(new
        {
            version,
            cookieName = CookieName,
            cookies = (registry?.Cookies ?? []).Select(c => new { name = c.Name, category = CategoryKey(c.Category) }),
        });
}
