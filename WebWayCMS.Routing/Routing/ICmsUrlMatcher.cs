namespace WebWayCMS.Routing;

/// <summary>
/// Finds the page a path of the site shows, at the request's read context: what <see cref="CMSRouteTransformer"/> dispatches
/// by, for code that needs the page and not its markup. The caller marks the request with the culture
/// (<see cref="WebWayCMS.Data.Services.Variants.CmsRequestCulture"/>) between the two calls, since the page is read in it.
/// </summary>
public interface ICmsUrlMatcher
{
    /// <summary>Splits the culture off <paramref name="path"/> and normalizes the rest.</summary>
    CmsUrlPath Read(string? path);

    /// <summary>What the normalized <paramref name="path"/> serves, or null for nothing.</summary>
    Task<CmsUrlMatch?> MatchAsync(string path, CancellationToken ct = default);
}
