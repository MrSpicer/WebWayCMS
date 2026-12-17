using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Primitives;

using WebWayCMS.Data.Services.Variants;

namespace WebWayCMS.Admin.Variants;

/// <summary>
/// Carries the write variant across admin navigation: admin links stop carrying <c>?culture=</c> (the selected-culture
/// cookie names the language), while the <c>segment</c> query value stays on one item's own screens (edit, history,
/// zone editor) and is dropped by every link to a list. <see cref="WithCulture"/> is only for explicit culture-switch
/// links (the edit form's "Edit in the default language" link); post-save redirects use
/// <see cref="AdminCultureUrls.WithCultureOverride"/> when the posted culture differs from the cookie.
/// </summary>
public static class AdminVariantUrls
{
    /// <summary><paramref name="url"/> carrying <paramref name="variant"/>'s segment (never its culture), other query values kept.</summary>
    public static string WithVariant(string url, ContentVariant variant)
    {
        if (string.IsNullOrEmpty(url))
            return url;
        return Rewrite(url, variant, [], culture: null);
    }

    /// <summary>
    /// <paramref name="url"/> in the default variant: its variant query values (and any <paramref name="alsoRemove"/>
    /// keys) dropped.
    /// </summary>
    public static string WithoutVariant(string url, params string[] alsoRemove)
        => string.IsNullOrEmpty(url) ? url : Rewrite(url, ContentVariant.Default, alsoRemove, culture: null);

    /// <summary>
    /// <paramref name="url"/> with only its <c>culture</c> query value removed (the segment is kept); any
    /// <paramref name="alsoRemove"/> keys are dropped too.
    /// </summary>
    public static string WithoutCulture(string url, params string[] alsoRemove)
        => string.IsNullOrEmpty(url) ? url : Rewrite(url, variant: null, alsoRemove, culture: null);

    /// <summary><paramref name="url"/> with its <c>culture</c> query value set to <paramref name="cultureTag"/>.</summary>
    public static string WithCulture(string url, string cultureTag)
        => string.IsNullOrEmpty(url) || string.IsNullOrWhiteSpace(cultureTag)
            ? url
            : Rewrite(url, variant: null, [], culture: cultureTag);

    private static string Rewrite(string url, ContentVariant? variant, string[] alsoRemove, string? culture)
    {
        var fragmentIndex = url.IndexOf('#');
        var fragment = fragmentIndex >= 0 ? url[fragmentIndex..] : string.Empty;
        var withoutFragment = fragmentIndex >= 0 ? url[..fragmentIndex] : url;

        var queryIndex = withoutFragment.IndexOf('?');
        var path = queryIndex >= 0 ? withoutFragment[..queryIndex] : withoutFragment;
        var existing = queryIndex >= 0
            ? QueryHelpers.ParseQuery(withoutFragment[queryIndex..])
            : new Dictionary<string, StringValues>();

        var query = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        foreach (var pair in existing)
        {
            if (string.Equals(pair.Key, ContentVariantScopeFilter.CultureKey, StringComparison.OrdinalIgnoreCase)
                || (variant != null && string.Equals(pair.Key, ContentVariantScopeFilter.SegmentKey, StringComparison.OrdinalIgnoreCase))
                || alsoRemove.Contains(pair.Key, StringComparer.OrdinalIgnoreCase))
                continue;
            query[pair.Key] = pair.Value.ToString();
        }

        if (!string.IsNullOrEmpty(culture))
            query[ContentVariantScopeFilter.CultureKey] = culture;
        if (variant is { Segment.Length: > 0 } withSegment && !IsListPath(path))
            query[ContentVariantScopeFilter.SegmentKey] = withSegment.Segment;

        return QueryHelpers.AddQueryString(path, query) + fragment;
    }

    /// <summary>True for the admin dashboard and a content type's index (a list link never carries a segment).</summary>
    internal static bool IsListPath(string path)
    {
        var segments = path.Trim('/').Split('/', StringSplitOptions.RemoveEmptyEntries);
        return segments.Length == 1 && string.Equals(segments[0], "wadmin", StringComparison.OrdinalIgnoreCase)
            || segments.Length == 2 && string.Equals(segments[0], "wadmin", StringComparison.OrdinalIgnoreCase);
    }
}
