using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Net.Http.Headers;

using WebWayCMS.Attributes;

namespace WebWayCMS.Controllers;

/// <summary>
/// Serves <c>/robots.txt</c>: every crawler may index the public site, but not the admin, previews, the account pages
/// or the API.
/// </summary>
/// <remarks>
/// In the core library so a rendering-only host serves it too. A host overrides it by shipping its own
/// <c>wwwroot/robots.txt</c>: the static file middleware answers before routing.
/// </remarks>
[AllowAnonymous]
// Occupies the pattern in the CMS route table so an editor cannot create a page at /robots.txt that would never resolve.
[CmsRoute("/robots.txt", Action = "Get", IsReserved = true)]
[Route("robots.txt")]
public sealed class RobotsController : Controller
{
    /// <summary>The paths crawlers are asked to stay out of.</summary>
    public static IReadOnlyList<string> DisallowedPaths { get; } = ["/wadmin", PreviewConstants.PathPrefix, "/Identity", "/api"];

    internal const string CacheControlValue = "public, max-age=3600";

    /// <summary>The robots.txt body.</summary>
    public static string Body { get; } =
        "User-agent: *\n" + string.Concat(DisallowedPaths.Select(p => $"Disallow: {p}\n"));

    [HttpGet("")]
    public IActionResult Get()
    {
        Response.Headers[HeaderNames.CacheControl] = CacheControlValue;
        return Content(Body, "text/plain; charset=utf-8");
    }
}
