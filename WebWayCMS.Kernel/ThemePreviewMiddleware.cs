using Microsoft.AspNetCore.Http;

using WebWayCMS.Data.Models;
using WebWayCMS.Routing;
using WebWayCMS.Services.Themes;

namespace WebWayCMS;

/// <summary>
/// Switches a draft preview to the theme of the page it previews (the request's path selects only the admin or
/// public side; a preview of an admin page uses the admin theme). Runs after routing, where the page is known.
/// </summary>
public sealed class ThemePreviewMiddleware
{
    private readonly RequestDelegate _next;
    private readonly IThemeContext _themes;

    public ThemePreviewMiddleware(RequestDelegate next, IThemeContext themes)
    {
        _next = next ?? throw new ArgumentNullException(nameof(next));
        _themes = themes ?? throw new ArgumentNullException(nameof(themes));
    }

    /// <param name="resolver">The request's own: it is scoped (it reads the site's database), and the middleware is
    /// created once, from the root provider.</param>
    public async Task InvokeAsync(HttpContext context, IPageThemeResolver resolver)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(resolver);
        if (!context.Request.Path.StartsWithSegments(PreviewConstants.PathPrefix, StringComparison.OrdinalIgnoreCase)
            || context.Items[CMSRouteTransformer.PageDataItemKey] is not PageDTO page)
        {
            await _next(context);
            return;
        }

        var theme = await resolver.ResolvePageThemeAsync(page.Version.NodeId, ct: context.RequestAborted);
        using var scope = _themes.UseForPage(theme);
        await _next(context);
    }
}
