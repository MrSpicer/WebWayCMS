using System.Globalization;

using Microsoft.AspNetCore.Http;

using WebWayCMS.Data.Services.Sites;

namespace WebWayCMS.Data.Services.Variants;

/// <summary>
/// The admin's selected culture: a browser cookie (per host), validated against the site's enabled cultures at the
/// start of every admin request (<c>/wadmin</c>, <c>/api</c>, <c>/Identity</c>). The default culture maps to the bare
/// default variant; an unknown or disabled tag falls back to the site's default culture.
/// </summary>
public static class AdminCultureSelection
{
    /// <summary>The browser cookie holding the selected culture's tag.</summary>
    public const string CookieName = "wwc_admin_culture";

    /// <summary>The <c>HttpContext.Items</c> key holding the validated selected culture tag for the request.</summary>
    public const string SelectionItemKey = "WebWayCMS:AdminCulture";

    /// <summary>The enabled culture matching <paramref name="culture"/> (or null when it is invalid or not enabled).</summary>
    public static string? ResolveEnabledCulture(string? culture, IReadOnlyList<SiteCultureInfo> cultures)
    {
        ArgumentNullException.ThrowIfNull(cultures);
        if (cultures.Count == 0)
            return null;

        var normalized = SiteCultures.Normalize(culture);
        if (normalized == null)
            return null;

        return cultures.FirstOrDefault(c => string.Equals(c.Culture, normalized, StringComparison.OrdinalIgnoreCase))?.Culture;
    }

    /// <summary>
    /// The selected culture tag for a cookie value: its enabled culture, else the site's default culture (null when
    /// the site enables no cultures).
    /// </summary>
    public static string? ResolveSelection(string? cookieCulture, IReadOnlyList<SiteCultureInfo> cultures)
    {
        ArgumentNullException.ThrowIfNull(cultures);
        if (cultures.Count == 0)
            return null;

        return ResolveEnabledCulture(cookieCulture, cultures)
            ?? cultures.FirstOrDefault(c => c.IsDefault)?.Culture;
    }

    /// <summary>The write variant for a selected culture tag: the default culture maps to the bare default variant.</summary>
    public static ContentVariant VariantFor(string? selectedCulture, IReadOnlyList<SiteCultureInfo> cultures)
    {
        ArgumentNullException.ThrowIfNull(cultures);
        var selected = ResolveEnabledCulture(selectedCulture, cultures);
        if (selected == null)
            return ContentVariant.Default;

        var match = cultures.First(c => string.Equals(c.Culture, selected, StringComparison.OrdinalIgnoreCase));
        return match.IsDefault ? ContentVariant.Default : new ContentVariant(match.Culture, string.Empty);
    }

    /// <summary>The culture tag a variant is shown as: its own culture, else the site's default culture tag.</summary>
    public static string CultureTagForVariant(ContentVariant variant, IReadOnlyList<SiteCultureInfo> cultures)
    {
        ArgumentNullException.ThrowIfNull(cultures);
        if (variant.Culture.Length > 0)
            return variant.Culture;
        return cultures.FirstOrDefault(c => c.IsDefault)?.Culture ?? string.Empty;
    }

    /// <summary>
    /// The request's selected culture tag: the middleware's recorded selection when valid, else the cookie (falling
    /// back to the site's default culture). Null when the site enables no cultures.
    /// </summary>
    public static string? SelectedCultureTag(HttpContext? http, IReadOnlyList<SiteCultureInfo> cultures)
    {
        ArgumentNullException.ThrowIfNull(cultures);
        if (ResolveEnabledCulture(http?.Items[SelectionItemKey] as string, cultures) is { } recorded)
            return recorded;
        return ResolveSelection(http?.Request.Cookies[CookieName], cultures);
    }

    /// <summary>
    /// The culture's home URL: bare for the default culture, prefixed for another enabled public culture. An
    /// admin-only culture (not public) has no visitor URLs, so the site's bare home opens instead.
    /// </summary>
    public static string HomeUrl(string? selectedCulture, IReadOnlyList<SiteCultureInfo> cultures)
    {
        ArgumentNullException.ThrowIfNull(cultures);
        var selected = ResolveEnabledCulture(selectedCulture, cultures);
        if (selected == null)
            return "/";

        var match = cultures.First(c => string.Equals(c.Culture, selected, StringComparison.OrdinalIgnoreCase));
        return match is { IsDefault: true } or { IsPublic: false } ? "/" : "/" + match.Culture;
    }

    /// <summary>
    /// The <c>?culture=</c> a post-save redirect must keep: the posted culture's enabled tag when it differs from the
    /// cookie's selection (a tab saving in another language), else null.
    /// </summary>
    public static string? RedirectCulture(string? postedCulture, string? cookieCulture, IReadOnlyList<SiteCultureInfo> cultures)
    {
        ArgumentNullException.ThrowIfNull(cultures);
        var posted = ResolveEnabledCulture(postedCulture, cultures);
        if (posted == null)
            return null;

        var selected = ResolveSelection(cookieCulture, cultures);
        return string.Equals(posted, selected, StringComparison.OrdinalIgnoreCase) ? null : posted;
    }

    /// <summary>The culture's name written in the language itself (<c>Français</c>, <c>Español</c>, <c>简体中文</c>).</summary>
    public static string DisplayName(string cultureTag)
    {
        var normalized = SiteCultures.Normalize(cultureTag);
        if (normalized == null)
            return cultureTag;

        if (normalized.StartsWith("zh-hans", StringComparison.Ordinal))
            return "简体中文";
        if (normalized.StartsWith("zh-hant", StringComparison.Ordinal))
            return "繁體中文";

        var culture = CultureInfo.GetCultureInfo(normalized);
        var native = culture.NativeName;
        return char.ToUpperInvariant(native[0]) + native[1..];
    }
}
