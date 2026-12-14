using System.Text.RegularExpressions;

using WebWayCMS.Data.Models;

namespace WebWayCMS.Data.Services.Sites;

/// <summary>
/// Culture-tag rules shared by the seed sync, the registry and the route/routing layers: a tag is trimmed,
/// lowercased and must look like a BCP 47 tag (<c>en</c>, <c>en-us</c>, <c>zh-hant-tw</c>). The default culture's
/// variant is <c>""</c>; every other culture is a URL prefix.
/// </summary>
public static partial class SiteCultures
{
    /// <summary>The default culture's variant culture (<c>""</c>), used with no URL prefix.</summary>
    public const string DefaultCulture = "";

    /// <summary>Trims, lowercases and validates a culture tag; returns null when it is not a plausible BCP 47 tag.</summary>
    public static string? Normalize(string? culture)
    {
        if (string.IsNullOrWhiteSpace(culture))
            return null;

        var normalized = culture.Trim().ToLowerInvariant();
        if (normalized.Length > SiteCultureDTO.CultureMaxLength)
            return null;
        return CulturePattern().IsMatch(normalized) ? normalized : null;
    }

    /// <summary>
    /// Maps a normalized culture tag to the write variant's culture: the site's default culture tag becomes
    /// <see cref="DefaultCulture"/> (the bare variant), an enabled non-default culture keeps its tag, and a tag the site
    /// does not have enabled returns null. A null <paramref name="cultures"/> list (the cultures are unknown) accepts
    /// the tag unchanged; an empty one has no enabled culture to match.
    /// </summary>
    public static string? ResolveVariantCulture(string normalized, IReadOnlyList<SiteCultureInfo>? cultures)
    {
        if (normalized.Length == 0)
            return DefaultCulture;
        if (cultures == null)
            return normalized;

        var match = cultures.FirstOrDefault(c => string.Equals(c.Culture, normalized, StringComparison.OrdinalIgnoreCase));
        return match switch
        {
            null => null,
            { IsDefault: true } => DefaultCulture,
            _ => match.Culture,
        };
    }

    [GeneratedRegex("^[a-z]{2,3}(-[a-z0-9]{2,8})*$")]
    private static partial Regex CulturePattern();
}
