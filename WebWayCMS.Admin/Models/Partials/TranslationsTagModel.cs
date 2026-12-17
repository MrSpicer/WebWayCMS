using WebWayCMS.Data.Services.Variants;

namespace WebWayCMS.Admin.Partials;

/// <summary>An admin list row's "translations" tag: the non-default cultures the item has a version in.</summary>
public sealed class TranslationsTagModel
{
    public IReadOnlyList<string> Cultures { get; init; } = [];

    /// <summary>
    /// The tag for <paramref name="variants"/>, or null when the item has no non-default culture (nothing renders).
    /// Segment variants are the <see cref="SegmentsTagModel"/>'s, not this one's.
    /// </summary>
    public static TranslationsTagModel? From(IReadOnlyList<ContentVariant> variants)
    {
        var cultures = variants
            .Where(v => v.Culture.Length > 0)
            .Select(v => v.Culture)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(v => v, StringComparer.OrdinalIgnoreCase)
            .ToList();

        return cultures.Count == 0 ? null : new TranslationsTagModel { Cultures = cultures };
    }
}
