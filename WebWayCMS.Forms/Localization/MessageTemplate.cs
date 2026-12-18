using System.Globalization;
using System.Text.RegularExpressions;

namespace WebWayCMS.Forms.Localization;

/// <summary>
/// A resource key with <c>{0}</c>-style placeholders, as a pattern matching the English message it formats
/// (<c>Component '{0}' not found.</c> matches <c>Component 'Faq' not found.</c>), and the translation to format with
/// the captured values.
/// </summary>
internal sealed partial class MessageTemplate
{
    private MessageTemplate(string key, Regex pattern, int argumentCount, string translation)
    {
        Key = key;
        Pattern = pattern;
        ArgumentCount = argumentCount;
        Translation = translation;
    }

    public string Key { get; }

    public Regex Pattern { get; }

    public int ArgumentCount { get; }

    public string Translation { get; }

    /// <summary>The template of <paramref name="key"/>, or <see langword="null"/> when it has no placeholder.</summary>
    public static MessageTemplate? TryCreate(string key, string translation)
    {
        var placeholders = Placeholder().Matches(key);
        if (placeholders.Count == 0)
            return null;

        var pattern = new System.Text.StringBuilder("^");
        var at = 0;
        var count = 0;
        foreach (Match placeholder in placeholders)
        {
            var index = int.Parse(placeholder.Groups[1].Value, CultureInfo.InvariantCulture);
            count = Math.Max(count, index + 1);
            pattern.Append(Regex.Escape(key[at..placeholder.Index]));
            pattern.Append("(?<p").Append(index.ToString(CultureInfo.InvariantCulture)).Append(">.+?)");
            at = placeholder.Index + placeholder.Length;
        }

        pattern.Append(Regex.Escape(key[at..])).Append('$');
        return new MessageTemplate(key, new Regex(pattern.ToString(), RegexOptions.Singleline | RegexOptions.CultureInvariant,
            TimeSpan.FromMilliseconds(100)), count, translation);
    }

    [GeneratedRegex(@"\{(\d)\}")]
    private static partial Regex Placeholder();
}
