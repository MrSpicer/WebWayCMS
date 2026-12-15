using Microsoft.AspNetCore.Http;

namespace WebWayCMS.Linking;

/// <summary>
/// How a routable widget tells the page head its URL in every language. On its own widget route (an article under
/// <c>/blog/{slug}</c>) only the widget knows which route values name the same item in another language (a
/// translated slug), so it reports them here while it renders; the page head (<c>&lt;cms-page-head&gt;</c>, emitted
/// by the layout after the page body rendered) fills the widget's route pattern in each culture with them. A widget
/// route with no report gets no <c>hreflang</c> links: a guessed URL would point at a page that does not exist.
/// </summary>
public static class WidgetRouteAlternates
{
    /// <summary>The <c>HttpContext.Items</c> key holding the reported values.</summary>
    public const string ItemKey = "CMS:WidgetRouteAlternates";

    /// <summary>
    /// Reports the widget's route values per variant culture (<c>""</c> = the site's default culture) in which its
    /// item exists. A culture that is missing falls back along its chain (<c>fr-ca</c> → <c>fr</c> → default), like
    /// the content a visitor of that culture reads.
    /// </summary>
    public static void Set(
        HttpContext httpContext, IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> valuesByCulture)
    {
        ArgumentNullException.ThrowIfNull(httpContext);
        ArgumentNullException.ThrowIfNull(valuesByCulture);
        httpContext.Items[ItemKey] = valuesByCulture;
    }

    /// <summary>The reported values, or null when the rendering widget reported none.</summary>
    public static IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>>? Get(HttpContext httpContext)
    {
        ArgumentNullException.ThrowIfNull(httpContext);
        return httpContext.Items[ItemKey] as IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>>;
    }

    /// <summary>
    /// <paramref name="pattern"/> with every <c>{name}</c> / <c>{name:constraint}</c> / <c>{name?}</c> parameter
    /// replaced by its URL-escaped value (an optional parameter with no value is dropped with its segment); null when
    /// a required parameter has no value or a brace is unbalanced.
    /// </summary>
    public static string? Fill(string pattern, IReadOnlyDictionary<string, string> values)
    {
        ArgumentNullException.ThrowIfNull(pattern);
        ArgumentNullException.ThrowIfNull(values);

        var segments = new List<string>();
        foreach (var segment in pattern.Split('/'))
        {
            var filled = FillSegment(segment, values, out var dropped);
            if (filled == null)
                return null;
            if (!dropped)
                segments.Add(filled);
        }

        var path = string.Join('/', segments);
        return path.Length == 0 ? "/" : path;
    }

    private static string? FillSegment(string segment, IReadOnlyDictionary<string, string> values, out bool dropped)
    {
        dropped = false;
        var result = new System.Text.StringBuilder();
        var i = 0;
        while (i < segment.Length)
        {
            if (segment[i] != '{')
            {
                result.Append(segment[i++]);
                continue;
            }

            // The parameter runs to its matching brace (a constraint may hold braces, e.g. a regex quantifier).
            var depth = 0;
            var end = i;
            for (; end < segment.Length; end++)
            {
                if (segment[end] == '{') depth++;
                else if (segment[end] == '}' && --depth == 0) break;
            }
            if (end >= segment.Length)
                return null;

            var body = segment[(i + 1)..end];
            var nameEnd = body.IndexOfAny([':', '=', '?']);
            var name = (nameEnd < 0 ? body : body[..nameEnd]).TrimStart('*');
            var optional = body.EndsWith('?');

            if (values.TryGetValue(name, out var value) && value.Length > 0)
                result.Append(Uri.EscapeDataString(value));
            else if (optional && i == 0 && end == segment.Length - 1)
                dropped = true;
            else
                return null;

            i = end + 1;
        }

        return result.ToString();
    }
}
