using Microsoft.AspNetCore.Http;

using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Data.Services.Variants;
using WebWayCMS.ViewComponents;

namespace WebWayCMS;

/// <summary>
/// Admin mode only: reads the selected-culture cookie for <c>/wadmin</c>, <c>/api</c> and <c>/Identity</c>, validates
/// it against the site's enabled cultures and records the selection in <see cref="AdminCultureSelection.SelectionItemKey"/>.
/// On <c>/wadmin</c> and <c>/api</c> it also sets the request culture and write variant, so the Dashboard (an ordinary
/// CMS route) and the admin editor load the selected culture. An unknown or disabled tag falls back to the default.
/// </summary>
public sealed class AdminCultureMiddleware
{
    private readonly RequestDelegate _next;

    public AdminCultureMiddleware(RequestDelegate next)
    {
        _next = next ?? throw new ArgumentNullException(nameof(next));
    }

    public async Task InvokeAsync(HttpContext context, ISiteContext site)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(site);

        var path = context.Request.Path.Value ?? string.Empty;
        if (!CoversPath(path))
        {
            await _next(context);
            return;
        }

        var cultures = site.Cultures;
        var cookie = context.Request.Cookies[AdminCultureSelection.CookieName];
        var selection = AdminCultureSelection.ResolveSelection(cookie, cultures);
        if (selection == null)
        {
            await _next(context);
            return;
        }

        context.Items[AdminCultureSelection.SelectionItemKey] = selection;

        if (IsContentSurface(path))
        {
            var variant = AdminCultureSelection.VariantFor(selection, cultures);
            if (variant != ContentVariant.Default)
            {
                context.Items[ContentVariantScope.ItemKey] = variant;
                context.Items[CmsRequestCulture.ItemKey] = variant.Culture;
            }
        }

        await _next(context);
    }

    /// <summary>The admin surfaces whose UI language and content culture follow the selected culture.</summary>
    public static bool CoversPath(string path)
        => AdminPathPrefix.Matches(path) || OnSegment(path, "/api") || OnSegment(path, "/Identity");

    private static bool IsContentSurface(string path)
        => AdminPathPrefix.Matches(path) || OnSegment(path, "/api");

    private static bool OnSegment(string path, string prefix)
        => path.Equals(prefix, StringComparison.OrdinalIgnoreCase)
            || path.StartsWith(prefix + "/", StringComparison.OrdinalIgnoreCase);
}
