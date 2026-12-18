using System.Globalization;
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

    /// <summary>
    /// Whether two normalized tags name the same written language: the same primary language subtag and no
    /// conflicting script. A tag's script is its own script subtag (<c>zh-hant</c>), else the script its culture data
    /// implies (<c>zh-tw</c> is Traditional, <c>zh-cn</c> Simplified), else none; a tag with no script matches either
    /// (<c>fr</c> and <c>fr-ca</c>, <c>zh</c> and <c>zh-hans</c>), but <c>zh-hans</c> never matches <c>zh-hant</c> or
    /// <c>zh-tw</c>.
    /// </summary>
    public static bool SameLanguage(string first, string second)
    {
        ArgumentNullException.ThrowIfNull(first);
        ArgumentNullException.ThrowIfNull(second);

        if (first.Split('-')[0] != second.Split('-')[0])
            return false;

        var firstScript = Script(first);
        var secondScript = Script(second);
        return firstScript == null || secondScript == null || firstScript == secondScript;
    }

    /// <summary>
    /// The script of a normalized tag (lowercase), or null: its own script subtag, else the first script subtag on
    /// its predefined culture's parent chain (<c>zh-tw</c> → <c>zh-Hant</c>). An unknown culture, or a host running
    /// with invariant globalization, has only the explicit subtag.
    /// </summary>
    private static string? Script(string tag)
    {
        if (ScriptSubtag(tag) is { } own)
            return own;

        try
        {
            for (var culture = CultureInfo.GetCultureInfo(tag, predefinedOnly: true); culture.Name.Length > 0; culture = culture.Parent)
            {
                if (ScriptSubtag(culture.Name) is { } implied)
                    return implied;
            }
        }
        catch (CultureNotFoundException)
        {
            // Not a culture the runtime knows: only an explicit subtag could name the script.
        }

        return null;
    }

    private static string? ScriptSubtag(string tag)
    {
        var parts = tag.Split('-');
        return parts.Length > 1 && parts[1].Length == 4 && parts[1].All(char.IsAsciiLetter)
            ? parts[1].ToLowerInvariant()
            : null;
    }

    [GeneratedRegex("^[a-z]{2,3}(-[a-z0-9]{2,8})*$")]
    private static partial Regex CulturePattern();
}
