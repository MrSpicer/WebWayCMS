using WebWayCMS.Data.Services.Variants;

namespace WebWayCMS.Services.Variants;

/// <summary>
/// Looks up a segment value against the registered variant axes: a module that uses segments declares them as the
/// options of an <see cref="IAdminVariantAxis"/> named <c>segment</c>. Core never knows the values itself, so a
/// non-empty segment is known only when an axis lists it; with no segment axis no non-empty segment is accepted.
/// </summary>
public static class AdminVariantAxes
{
    /// <summary>True for the default segment, or when the registered <c>segment</c> axis offers <paramref name="segment"/>.</summary>
    public static bool IsKnownSegment(string segment, IEnumerable<IAdminVariantAxis>? axes)
    {
        if (segment.Length == 0)
            return true;

        var axis = axes?.FirstOrDefault(a => string.Equals(a.Name, ContentSegments.AxisName, StringComparison.OrdinalIgnoreCase));
        return axis != null && axis.GetOptions().Any(o => string.Equals(o.Value, segment, StringComparison.Ordinal));
    }
}
