namespace WebWayCMS.Routing;

/// <summary>A site path as the CMS route table reads it.</summary>
/// <param name="Culture">The culture its first segment names (an enabled public culture that is not the default), else empty.</param>
/// <param name="Path">The path without that segment, in lower case and without a trailing slash; <c>/</c> for the root.</param>
/// <param name="IsUnreachable">Whether a reserved path stands behind the culture (<c>/fr/wadmin</c>), which nothing serves.</param>
public sealed record CmsUrlPath(string Culture, string Path, bool IsUnreachable);
