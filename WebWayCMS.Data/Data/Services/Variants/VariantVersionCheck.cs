using WebWayCMS.Data.Models;

namespace WebWayCMS.Data.Services.Variants;

/// <summary>
/// The version check of a write in a variant: an edit is compared with the write variant's own current draft only. A
/// version read from another variant (the fallback a translation starts from) never makes the write stale, so an edit
/// of the default language in another tab cannot refuse a new translation.
/// </summary>
public static class VariantVersionCheck
{
    /// <summary>
    /// Whether <paramref name="loaded"/> (the current draft the write would replace, read with fallback) is past
    /// <paramref name="expectedVersionNumber"/> for a write in <paramref name="writeVariant"/>.
    /// </summary>
    public static bool IsStale(ContentVersion loaded, int? expectedVersionNumber, ContentVariant writeVariant)
    {
        ArgumentNullException.ThrowIfNull(loaded);
        return expectedVersionNumber is { } expected
               && new ContentVariant(loaded.Culture, loaded.Segment) == writeVariant
               && loaded.VersionNumber != expected;
    }
}
