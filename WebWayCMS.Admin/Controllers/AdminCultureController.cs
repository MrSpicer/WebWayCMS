using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

using WebWayCMS.Admin.Variants;
using WebWayCMS.Controllers.Admin.Handlers;
using WebWayCMS.Data.Services.Permissions;
using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Data.Services.Variants;
using WebWayCMS.Services.Permissions;

namespace WebWayCMS.Controllers.Admin;

/// <summary>
/// Sets the admin's selected culture (the navbar dropdown): only a culture the current site enables is accepted, and
/// only a local return URL is followed. On an item's own screen the redirect lands on its version history in the new
/// culture (a culture-neutral screen has no translations, so it stays put); lists drop the segment. A post with <c>stay</c> (the zone editor's language tabs) returns to the same screen. The selected culture is kept in a browser cookie for the admin surfaces.
/// </summary>
[RequirePermission(KernelPermissions.UseAdmin)]
[Route("wadmin/culture")]
public class AdminCultureController : Controller
{
    private readonly ISiteContext _site;
    private readonly IAdminHandlerRegistry? _handlers;

    public AdminCultureController(ISiteContext site, IAdminHandlerRegistry? handlers = null)
    {
        _site = site ?? throw new ArgumentNullException(nameof(site));
        _handlers = handlers;
    }

    [HttpPost("")]
    [ValidateAntiForgeryToken]
    public IActionResult Change([FromForm] string? culture, [FromForm] string? returnUrl, [FromForm] bool stay = false)
    {
        var resolved = AdminCultureSelection.ResolveEnabledCulture(culture, _site.Cultures);
        if (resolved == null)
            return BadRequest("The requested culture is not enabled for this site.");

        Response.Cookies.Append(AdminCultureSelection.CookieName, resolved, new CookieOptions
        {
            HttpOnly = true,
            SameSite = SameSiteMode.Lax,
            Secure = Request.IsHttps,
            IsEssential = true,
            Path = "/",
            MaxAge = TimeSpan.FromDays(365),
        });

        var local = Url.LocalOrDefault(returnUrl, "/wadmin")!;
        // The zone editor's language tabs: the same screen in the other language, not the item's history.
        if (stay)
            return LocalRedirect(AdminVariantUrls.WithoutCulture(local));

        var isContentType = _handlers == null
            ? null
            : new Func<string, bool>(key => _handlers.GetHandler(key) is { IsCultureNeutral: false });
        return LocalRedirect(AdminCultureUrls.RedirectAfterCultureChange(local, isContentType));
    }
}
