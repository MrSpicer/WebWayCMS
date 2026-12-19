using WebWayCMS.Data.Services.Sites;

namespace WebWayCMS;

/// <summary>
/// The paths that answer only on a host name that serves the admin (<see cref="SiteResolution.ServesAdmin"/>):
/// <c>/wadmin</c>, <c>/_preview</c>, <c>/Identity</c>, <c>/api</c> and <c>/mcp</c>, plus those modules add.
/// </summary>
public sealed class AdminPathOptions
{
    /// <summary>Further path prefixes, matched on a segment boundary, case-insensitively.</summary>
    public ISet<string> Paths { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Whether <paramref name="path"/> is an admin path or below one. Repeated leading slashes are ignored, as the CMS
    /// route table ignores them.
    /// </summary>
    public bool Covers(string? path)
    {
        var normalized = "/" + path?.TrimStart('/');
        return CmsReservedPaths.IsReserved(normalized)
               || Paths.Any(prefix => normalized.Equals(prefix, StringComparison.OrdinalIgnoreCase)
                                      || normalized.StartsWith(prefix.TrimEnd('/') + "/", StringComparison.OrdinalIgnoreCase));
    }
}
