namespace WebWayCMS.Content;

/// <summary>
/// Picks the known field name closest to a misspelled one (case-insensitive Levenshtein distance), for
/// the "did you mean" hint of <see cref="ContentFieldMerger"/>'s unknown-field error.
/// </summary>
internal static class ContentFieldSuggester
{
    /// <summary>
    /// The candidate nearest to <paramref name="name"/> within <c>max(2, length / 4)</c> edits (ties broken
    /// alphabetically), or <c>null</c> when none is that close.
    /// </summary>
    public static string? Suggest(string name, IEnumerable<string> candidates)
    {
        var threshold = Math.Max(2, name.Length / 4);
        return candidates
            .Select(c => (Name: c, Distance: Distance(name.ToLowerInvariant(), c.ToLowerInvariant())))
            .Where(c => c.Distance <= threshold)
            .OrderBy(c => c.Distance)
            .ThenBy(c => c.Name, StringComparer.Ordinal)
            .Select(c => c.Name)
            .FirstOrDefault();
    }

    /// <summary>The Levenshtein edit distance between <paramref name="a"/> and <paramref name="b"/>.</summary>
    internal static int Distance(string a, string b)
    {
        var previous = new int[b.Length + 1];
        var current = new int[b.Length + 1];
        for (var j = 0; j <= b.Length; j++)
            previous[j] = j;

        for (var i = 1; i <= a.Length; i++)
        {
            current[0] = i;
            for (var j = 1; j <= b.Length; j++)
            {
                var cost = a[i - 1] == b[j - 1] ? 0 : 1;
                current[j] = Math.Min(Math.Min(current[j - 1] + 1, previous[j] + 1), previous[j - 1] + cost);
            }
            (previous, current) = (current, previous);
        }
        return previous[b.Length];
    }
}
