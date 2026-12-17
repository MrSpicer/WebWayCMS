using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Primitives;

using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Data.Services.Variants;

namespace WebWayCMS.Admin.Variants;

/// <summary>
/// The selected-culture flow's URL helpers: the dropdown's local return URL, the item-screen → version-history rewrite
/// when switching culture, and the <c>?culture=</c> override a post-save redirect keeps when the posted culture differs
/// from the cookie (a tab saving in another language).
/// </summary>
public static class AdminCultureUrls
{
    /// <summary>The current screen's URL without its variant culture, for the culture dropdown's <c>returnUrl</c>.</summary>
    public static string CultureSwitchReturnUrl(HttpContext http)
    {
        ArgumentNullException.ThrowIfNull(http);
        var current = $"{http.Request.PathBase}{http.Request.Path}{http.Request.QueryString}";
        return AdminVariantUrls.WithoutCulture(current);
    }

    /// <summary>
    /// Where the culture dropdown lands: an item's own screen (edit form, version history, page/layout zone editor or
    /// page history) returns to that item's version history; a list drops the segment; other screens keep their path.
    /// The culture query is always dropped (the new cookie selects the language).
    /// <paramref name="isAdminContentType"/> distinguishes content-type screens from CMS pages whose path merely
    /// looks like <c>/wadmin/{type}/edit/{id}</c> (e.g. the Users page's user screen).
    /// </summary>
    public static string RedirectAfterCultureChange(string returnUrl, Func<string, bool>? isAdminContentType = null)
    {
        var fragmentIndex = returnUrl.IndexOf('#');
        var fragment = fragmentIndex >= 0 ? returnUrl[fragmentIndex..] : string.Empty;
        var withoutFragment = fragmentIndex >= 0 ? returnUrl[..fragmentIndex] : returnUrl;

        var queryIndex = withoutFragment.IndexOf('?');
        var path = queryIndex >= 0 ? withoutFragment[..queryIndex] : withoutFragment;
        var parsed = queryIndex >= 0
            ? QueryHelpers.ParseQuery(withoutFragment[queryIndex..])
            : new Dictionary<string, StringValues>();

        var segments = path.Trim('/').Split('/', StringSplitOptions.RemoveEmptyEntries)
            .Select(s => s.ToLowerInvariant())
            .ToArray();
        var segment = parsed.TryGetValue(ContentVariantScopeFilter.SegmentKey, out var values) && !StringValues.IsNullOrEmpty(values)
            ? values.ToString()
            : null;

        if (HistoryTarget(segments, isAdminContentType) is { } history)
            return WithSegment(history, segment) + fragment;

        var query = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        foreach (var pair in parsed)
        {
            if (string.Equals(pair.Key, ContentVariantScopeFilter.CultureKey, StringComparison.OrdinalIgnoreCase))
                continue;
            if (IsListPath(segments) && string.Equals(pair.Key, ContentVariantScopeFilter.SegmentKey, StringComparison.OrdinalIgnoreCase))
                continue;
            query[pair.Key] = pair.Value.ToString();
        }

        var normalizedPath = "/" + string.Join('/', segments);
        return QueryHelpers.AddQueryString(normalizedPath, query) + fragment;
    }

    /// <summary>
    /// The <c>?culture=</c> value a post-save redirect keeps: the posted/query culture's enabled tag when it differs from
    /// the selected-culture cookie, else null.
    /// </summary>
    public static string? CultureOverride(HttpContext http, IReadOnlyList<SiteCultureInfo> cultures)
    {
        ArgumentNullException.ThrowIfNull(http);
        ArgumentNullException.ThrowIfNull(cultures);

        var posted = ReadCulture(http);
        var cookie = http.Request.Cookies[AdminCultureSelection.CookieName];
        return AdminCultureSelection.RedirectCulture(posted, cookie, cultures);
    }

    /// <summary><paramref name="url"/> with <c>?culture=</c> kept when the posted culture differs from the cookie.</summary>
    public static string WithCultureOverride(string url, HttpContext http, IReadOnlyList<SiteCultureInfo> cultures)
    {
        var culture = CultureOverride(http, cultures);
        return culture == null ? url : AdminVariantUrls.WithCulture(url, culture);
    }

    private static string? ReadCulture(HttpContext http)
    {
        if (http.Request.Query.TryGetValue(ContentVariantScopeFilter.CultureKey, out var query)
            && !StringValues.IsNullOrEmpty(query))
            return query.ToString();

        if (http.Request.HasFormContentType
            && http.Request.Form.TryGetValue(ContentVariantScopeFilter.CultureKey, out var form)
            && !StringValues.IsNullOrEmpty(form))
            return form.ToString();

        return null;
    }

    private static string? HistoryTarget(string[] segments, Func<string, bool>? isAdminContentType)
    {
        if (segments.Length < 4 || !string.Equals(segments[0], "wadmin", StringComparison.Ordinal))
            return null;

        // /wadmin/contentzones/page/{id}[/history...] and /wadmin/contentzones/layout/{id}[/history...]
        if (string.Equals(segments[1], "contentzones", StringComparison.Ordinal))
        {
            if (string.Equals(segments[2], "page", StringComparison.Ordinal))
                return $"/wadmin/pages/versions/{segments[3]}";
            if (string.Equals(segments[2], "layout", StringComparison.Ordinal))
                return $"/wadmin/pagelayouts/versions/{segments[3]}";
            return null;
        }

        // /wadmin/{contentType}/edit/{id} and /wadmin/{contentType}/versions/{nodeId}[/edit/{versionId}]
        if ((string.Equals(segments[2], "edit", StringComparison.Ordinal)
                || string.Equals(segments[2], "versions", StringComparison.Ordinal))
            && (isAdminContentType == null || isAdminContentType(segments[1])))
            return $"/wadmin/{segments[1]}/versions/{segments[3]}";

        return null;
    }

    private static bool IsListPath(string[] segments)
        => segments.Length == 1 && string.Equals(segments[0], "wadmin", StringComparison.Ordinal)
            || segments.Length == 2 && string.Equals(segments[0], "wadmin", StringComparison.Ordinal);

    private static string WithSegment(string path, string? segment)
        => string.IsNullOrEmpty(segment)
            ? path
            : QueryHelpers.AddQueryString(path, new Dictionary<string, string?> { [ContentVariantScopeFilter.SegmentKey] = segment });
}
