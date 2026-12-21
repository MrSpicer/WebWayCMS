using WebWayCMS.Data.Models;

namespace WebWayCMS.Data.Services.Settings;

/// <summary>A tenant/site setting row as shown to an admin: secrets are write-only (value null, is-set true).</summary>
public sealed record SiteSettingView(string Key, string? Value, bool IsSecret, bool IsSet);

/// <summary>
/// Layered per-site/tenant configuration: host configuration, then the tenant setting, then the site setting.
/// Secrets are protected with Data Protection (purpose <c>WebWayCMS.SiteSettings</c>). When the stored settings can't be
/// read, the last known ones apply; with none known a read throws <see cref="SiteSettingsUnavailableException"/>.
/// </summary>
public interface ISiteSettings
{
    /// <summary>The effective value of <paramref name="key"/> for the current site, or null when none is set.</summary>
    string? Get(string key);

    /// <summary>Binds <typeparamref name="TOptions"/> from the current site's layered configuration section.</summary>
    TOptions Bind<TOptions>(string sectionName) where TOptions : class, new();

    /// <summary>Stores (or replaces) a setting. Returns false with an error for a key outside the allow-list.</summary>
    Task<(bool Success, string? ErrorMessage)> SetAsync(
        SiteSettingScope scope, Guid scopeId, string key, string value, bool isSecret, CancellationToken ct = default);

    /// <summary>Lists the known keys with their value for <paramref name="scope"/>; secrets hide their value.</summary>
    Task<IReadOnlyList<SiteSettingView>> ListAsync(SiteSettingScope scope, Guid scopeId, CancellationToken ct = default);
}
