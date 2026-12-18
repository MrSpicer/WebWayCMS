using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace WebWayCMS.Forms.Localization;

/// <summary>
/// The translations a page's scripts read through <c>window.WebWayText</c> (<c>cms-text.js</c>): a layout renders
/// <see cref="Build"/> into <c>&lt;html data-cms-text&gt;</c>, a data attribute rather than an inline script, so the
/// CSP needs no <c>'unsafe-inline'</c>.
/// </summary>
public static class CmsScriptText
{
    private static readonly JsonSerializerOptions Options = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>
    /// The JSON object of every key whose translation differs from it, or <see langword="null"/> (no attribute)
    /// under the neutral culture, when the scripts use their English keys.
    /// </summary>
    public static string? Build(IEnumerable<string> keys, Func<string, string> translate)
    {
        ArgumentNullException.ThrowIfNull(keys);
        ArgumentNullException.ThrowIfNull(translate);
        if (string.IsNullOrEmpty(CultureInfo.CurrentUICulture.Name))
            return null;

        var texts = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (var key in keys)
        {
            var value = translate(key);
            if (!string.Equals(value, key, StringComparison.Ordinal))
                texts[key] = value;
        }

        return JsonSerializer.Serialize(texts, Options);
    }
}
