using WebWayCMS.Data.Services.Variants;
using WebWayCMS.Services.Variants;

namespace WebWayCMS.Admin.Partials;

/// <summary>
/// An admin list row's "segments" tag (the partial <c>_SegmentsTag</c>): the segments an item has a version in,
/// named by the registered segment axis instead of the raw ids the translations tag printed. Nothing when the item
/// has no segment variant.
/// </summary>
public sealed class SegmentsTagModel
{
    public IReadOnlyList<string> Segments { get; init; } = [];

    /// <summary>
    /// The tag for <paramref name="variants"/>, or null when the item has no segment variant. Each segment is
    /// named by its axis option's label (its raw value when the axis does not offer it), so a module's segment
    /// reads as its admin name.
    /// </summary>
    public static SegmentsTagModel? From(
        IReadOnlyList<ContentVariant> variants, IReadOnlyList<ContentVariantAxisOption>? options)
    {
        var segments = variants
            .Where(v => v != ContentVariant.Default && v.Segment.Length > 0)
            .Select(v => options?.FirstOrDefault(o => string.Equals(o.Value, v.Segment, StringComparison.Ordinal))?.Label
                         ?? v.Segment)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(s => s, StringComparer.OrdinalIgnoreCase)
            .ToList();
        return segments.Count == 0 ? null : new SegmentsTagModel { Segments = segments };
    }
}
