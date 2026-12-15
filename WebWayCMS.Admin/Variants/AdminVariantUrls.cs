using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Primitives;

using WebWayCMS.Data.Services.Variants;

namespace WebWayCMS.Admin.Variants;

/// <summary>
/// Carries the write variant across admin navigation: a link, redirect or return URL keeps <c>?culture=</c>/
/// <c>?segment=</c> so the next screen edits the same language. The default variant leaves the URL unchanged.
/// </summary>
public static class AdminVariantUrls
{
    /// <summary><paramref name="url"/> with its variant query values replaced by <paramref name="variant"/>'s.</summary>
    public static string WithVariant(string url, ContentVariant variant)
    {
        if (string.IsNullOrEmpty(url) || (variant.Culture.Length == 0 && variant.Segment.Length == 0))
            return url;
        return Rewrite(url, variant, []);
    }

    /// <summary>
    /// <paramref name="url"/> in the default variant: its variant query values (and any <paramref name="alsoRemove"/>
    /// keys) dropped, e.g. the edit form's "Edit in the default language" link.
    /// </summary>
    public static string WithoutVariant(string url, params string[] alsoRemove)
        => string.IsNullOrEmpty(url) ? url : Rewrite(url, ContentVariant.Default, alsoRemove);

    private static string Rewrite(string url, ContentVariant variant, string[] alsoRemove)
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
            if (IsVariantKey(pair.Key) || alsoRemove.Contains(pair.Key, StringComparer.OrdinalIgnoreCase))
                continue;
            query[pair.Key] = pair.Value.ToString();
        }

        if (variant.Culture.Length > 0)
            query[ContentVariantScopeFilter.CultureKey] = variant.Culture;
        if (variant.Segment.Length > 0)
            query[ContentVariantScopeFilter.SegmentKey] = variant.Segment;

        return QueryHelpers.AddQueryString(path, query) + fragment;
    }

    private static bool IsVariantKey(string key)
        => string.Equals(key, ContentVariantScopeFilter.CultureKey, StringComparison.OrdinalIgnoreCase)
        || string.Equals(key, ContentVariantScopeFilter.SegmentKey, StringComparison.OrdinalIgnoreCase);
}
