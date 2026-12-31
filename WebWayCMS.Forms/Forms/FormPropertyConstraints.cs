using System.Text.RegularExpressions;

using WebWayCMS.Attributes;

namespace WebWayCMS.Forms;

/// <summary>
/// The server-side checks of a field's <c>[FormProperty]</c> bounds (min, max, max length, pattern) and of a Url or Email field's format — one
/// implementation shared by the upsert-model validator, the widget registry and the page-controller registry,
/// so their rules and messages cannot drift apart. Required is checked by each caller (what counts as empty
/// differs between them).
/// </summary>
/// <remarks>
/// <see cref="Pattern"/> follows the HTML <c>pattern</c> attribute the form renders: an empty value is not
/// checked (that is what required is for) and the pattern must match the whole value, as if wrapped in
/// <c>^(?:…)$</c>. A match is bounded by <see cref="PatternTimeout"/>; a pattern that times out counts as a
/// mismatch.
/// </remarks>
public static class FormPropertyConstraints
{
    /// <summary>How long one pattern match may run before the value is treated as not matching.</summary>
    public static readonly TimeSpan PatternTimeout = TimeSpan.FromSeconds(1);

    /// <summary>
    /// Whether a configuration value counts as missing for a required field: null, a blank string, or an empty
    /// <see cref="Guid"/> (an unset picker). The rule both configuration registries apply.
    /// </summary>
    public static bool IsMissing(object? value)
        => value == null || (value is string s && string.IsNullOrWhiteSpace(s)) || (value is Guid g && g == Guid.Empty);

    /// <summary>The constraint errors of <paramref name="value"/> against <paramref name="property"/>.</summary>
    public static IReadOnlyList<string> Check(FormPropertyInfo property, object? value)
    {
        ArgumentNullException.ThrowIfNull(property);
        return Check(property.Label, value, property.Min, property.Max, property.MaxLength,
            property.Pattern, property.PatternErrorMessage, property.EditorType);
    }

    /// <summary>
    /// The constraint errors of <paramref name="value"/>, labelled with <paramref name="label"/>. A null
    /// value has none; min/max apply to anything that parses as a number, max length, pattern and the format of
    /// <paramref name="editorType"/> (<see cref="IsUrl"/>, <see cref="IsEmail"/>) to strings.
    /// </summary>
    public static IReadOnlyList<string> Check(
        string label, object? value, double? min, double? max, int? maxLength, string? pattern, string? patternErrorMessage,
        EditorType editorType = EditorType.Text)
    {
        var errors = new List<string>();
        if (value == null)
            return errors;

        if ((min.HasValue || max.HasValue) && double.TryParse(value.ToString(), out var number))
        {
            if (min.HasValue && number < min.Value)
                errors.Add($"{label} must be at least {min.Value}.");
            if (max.HasValue && number > max.Value)
                errors.Add($"{label} must be at most {max.Value}.");
        }

        if (value is string text)
        {
            if (maxLength.HasValue && text.Length > maxLength.Value)
                errors.Add($"{label} must not exceed {maxLength.Value} characters.");

            if (!string.IsNullOrEmpty(pattern) && !MatchesPattern(text, pattern))
                errors.Add(string.IsNullOrEmpty(patternErrorMessage) ? $"{label} has an invalid format." : patternErrorMessage);
            else if (editorType == EditorType.Url && !IsUrl(text))
                errors.Add($"{label} must be a web address (http or https), a path that starts with /, or a mailto: or tel: link.");
            else if (editorType == EditorType.Email && !IsEmail(text))
                errors.Add($"{label} must be an email address.");
        }

        return errors;
    }

    /// <summary>
    /// Whether <paramref name="text"/> is safe and usable as a link's target: an absolute http(s) address, a path on this
    /// site (<c>/about</c>), or a <c>mailto:</c> or <c>tel:</c> link; blank passes. Every other scheme is refused
    /// (<c>javascript:</c> would run in a visitor's browser), and so is what a browser reads as another host
    /// (<c>//host</c>, <c>/\host</c>) or silently rewrites (control characters).
    /// </summary>
    public static bool IsUrl(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var url = text.Trim();
        if (url.Length == 0)
            return true;
        if (url.Any(char.IsControl))
            return false;
        if (url[0] == '/')
            return url.Length == 1 || url[1] is not ('/' or '\\');

        foreach (var scheme in new[] { "mailto:", "tel:" })
            if (url.StartsWith(scheme, StringComparison.OrdinalIgnoreCase))
                return url.Length > scheme.Length;

        // The prefix too: Uri also accepts "http:host", which a browser may read as a relative address.
        return (url.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || url.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            && Uri.TryCreate(url, UriKind.Absolute, out _);
    }

    /// <summary>Whether <paramref name="text"/> is one plain email address, by the rule of the browser's own email input; blank passes.</summary>
    public static bool IsEmail(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var address = text.Trim();
        return address.Length == 0 || MatchesPattern(address, EmailPattern);
    }

    // The HTML standard's "valid e-mail address".
    private const string EmailPattern =
        @"[a-zA-Z0-9.!#$%&'*+/=?^_`{|}~-]+@[a-zA-Z0-9](?:[a-zA-Z0-9-]{0,61}[a-zA-Z0-9])?(?:\.[a-zA-Z0-9](?:[a-zA-Z0-9-]{0,61}[a-zA-Z0-9])?)*";

    /// <summary>
    /// True when <paramref name="text"/> satisfies <paramref name="pattern"/> with HTML <c>pattern</c>
    /// semantics: empty passes, otherwise the whole value must match within <see cref="PatternTimeout"/>.
    /// </summary>
    public static bool MatchesPattern(string text, string pattern)
    {
        if (text.Length == 0)
            return true;

        try
        {
            return Regex.IsMatch(text, $"^(?:{pattern})$", RegexOptions.None, PatternTimeout);
        }
        catch (RegexMatchTimeoutException)
        {
            return false;
        }
    }
}
