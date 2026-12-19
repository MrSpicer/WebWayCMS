using Microsoft.AspNetCore.Http;

using WebWayCMS.Data.Models;

namespace WebWayCMS.Data.Services.Sites;

/// <summary>What <see cref="ISiteResolver"/> found for a request's host name.</summary>
/// <param name="SiteId">
/// The site to show; null when no site exists yet, or for an unknown host name under <see cref="UnknownHostMode.NotFound"/>.
/// </param>
/// <param name="Kind">What the host name serves; null when no site has the host name.</param>
/// <param name="ServesAdmin">Whether the admin paths answer on the host name.</param>
/// <param name="IsRefused">Whether every path of the host name answers 404.</param>
public sealed record SiteResolution(Guid? SiteId, SiteHostnameKind? Kind, bool ServesAdmin, bool IsRefused)
{
    private static readonly object ItemKey = new();

    /// <summary>What was resolved for the request, or null when nothing has asked yet.</summary>
    public static SiteResolution? Of(HttpContext context) => context.Items[ItemKey] as SiteResolution;

    internal SiteResolution StoreOn(HttpContext context)
    {
        context.Items[ItemKey] = this;
        return this;
    }
}
