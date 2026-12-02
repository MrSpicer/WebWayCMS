using System.Collections.Frozen;

namespace WebWayCMS.Controllers.Admin.Handlers;

/// <summary>
/// Which content types the admin treats as CMS plumbing rather than content: the navbar lists them under
/// Advanced instead of Content, and the Dashboard shows them in its System section. One list, so the two agree.
/// </summary>
public static class AdminNavigationGroups
{
    // TODO: temporary — replace with a generic admin navigation mechanism.
    /// <summary>The content type keys the Advanced dropdown links to (case-insensitive).</summary>
    public static IReadOnlySet<string> AdvancedContentTypeKeys { get; } = new[]
    {
        "widgets", "pagetypes", "contentzones", "contenttypes", "contentzoneitems", "routes"
    }.ToFrozenSet(StringComparer.OrdinalIgnoreCase);

    /// <summary>Whether <paramref name="contentTypeKey"/> is one of <see cref="AdvancedContentTypeKeys"/>.</summary>
    public static bool IsAdvanced(string? contentTypeKey)
        => contentTypeKey != null && AdvancedContentTypeKeys.Contains(contentTypeKey);
}
