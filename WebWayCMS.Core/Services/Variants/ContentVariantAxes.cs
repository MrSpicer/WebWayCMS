using WebWayCMS.Data.Services.Variants;

namespace WebWayCMS.Services.Variants;

/// <summary>
/// Looks up a segment value against the registered variant axes: a module that uses segments declares them as the
/// options of an <see cref="IContentVariantAxis"/> named <c>segment</c>. Core never knows the values itself, so a
/// non-empty segment is known only when an axis lists it; with no segment axis no non-empty segment is accepted.
/// </summary>
public static class ContentVariantAxes
{
    /// <summary>
    /// Reads an axis's choices with the default variant open: a module's axis reads its own content (e.g. segment
    /// items), which is default-variant content; under a selected segment the ambient scope would otherwise hide
    /// them and the switcher could not leave the segment.
    /// </summary>
    public static IReadOnlyList<ContentVariantAxisOption> GetOptions(IContentVariantAxis axis, IContentVariantScope? scope = null)
    {
        ArgumentNullException.ThrowIfNull(axis);
        if (scope == null)
            return axis.GetOptions();

        using (scope.Use(ContentVariant.Default))
            return axis.GetOptions();
    }

    /// <summary>True for the default segment, or when the registered <c>segment</c> axis offers <paramref name="segment"/>.</summary>
    public static bool IsKnownSegment(string segment, IEnumerable<IContentVariantAxis>? axes, IContentVariantScope? scope = null)
    {
        if (segment.Length == 0)
            return true;

        var axis = axes?.FirstOrDefault(a => string.Equals(a.Name, ContentSegments.AxisName, StringComparison.OrdinalIgnoreCase));
        return axis != null && GetOptions(axis, scope).Any(o => string.Equals(o.Value, segment, StringComparison.Ordinal));
    }
}
