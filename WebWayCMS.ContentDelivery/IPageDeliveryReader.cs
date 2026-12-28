using Microsoft.AspNetCore.Http;

using WebWayCMS.ContentDelivery.Models;

namespace WebWayCMS.ContentDelivery;

/// <summary>The page at a URL of the site, as data.</summary>
public interface IPageDeliveryReader
{
    /// <summary>
    /// The page the site shows at <paramref name="path"/> with its settings, head, layout and zones, or null when it shows none to an
    /// anonymous visitor. Marks <paramref name="httpContext"/> with the language the path names.
    /// </summary>
    Task<DeliveredPage?> GetByUrlAsync(HttpContext httpContext, string path, CancellationToken ct = default);
}
