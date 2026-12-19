using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Net.Http.Headers;

using WebWayCMS.Attributes;
using WebWayCMS.Data.Services.Settings;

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

    private readonly ISiteSettings? _siteSettings;

    public RobotsController(ISiteSettings? siteSettings = null)
        => _siteSettings = siteSettings;

    /// <summary>The body for a site: the standard paths plus any extra Disallow entries it configured.</summary>
    public static string BodyFor(ISiteSettings? siteSettings)
    {
        if (siteSettings == null)
            return Body;
        var extra = new List<string>();
        foreach (var key in new[] { "Robots:Disallow", "Robots:ExtraDisallow" })
        {
            var value = siteSettings.Get(key);
            if (string.IsNullOrEmpty(value))
                continue;
            foreach (var entry in value.Split([',', ';', '\n', '\r'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                if (!extra.Contains(entry, StringComparer.Ordinal))
                    extra.Add(entry);
        }
        if (extra.Count == 0)
            return Body;
        return "User-agent: *\n" + string.Concat(DisallowedPaths.Concat(extra).Select(p => $"Disallow: {p}\n"));
    }

    [HttpGet("")]
    public IActionResult Get()
    {
        Response.Headers[HeaderNames.CacheControl] = CacheControlValue;
        return Content(BodyFor(_siteSettings), "text/plain; charset=utf-8");
    }
}
