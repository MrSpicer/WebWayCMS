using WebWayCMS.Data.Services.Variants;

namespace WebWayCMS.Admin.Partials;

/// <summary>An admin list row's "translations" tag: the non-default variants the item has.</summary>
public sealed class TranslationsTagModel
{
    public IReadOnlyList<string> Cultures { get; init; } = [];

    /// <summary>
    /// The tag for <paramref name="variants"/>, or null when the item has no non-default variant (nothing renders).
    /// A segment-only variant shows its segment key, since that is what the module switches.
    /// </summary>
    public static TranslationsTagModel? From(IReadOnlyList<ContentVariant> variants)
    {
        var cultures = variants
            .Where(v => v != ContentVariant.Default && (v.Culture.Length > 0 || v.Segment.Length > 0))
            .Select(v => v.Culture.Length > 0 ? v.Culture : v.Segment)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(v => v, StringComparer.OrdinalIgnoreCase)
            .ToList();

        return cultures.Count == 0 ? null : new TranslationsTagModel { Cultures = cultures };
    }
}
