using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Razor;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace WebWayCMS.Pages;

/// <summary>
/// Applies a page controller's page layout to its view. <see cref="Controllers.PageControllerBase{TConfig}"/> marks the
/// request with the layout's path (<see cref="Mark"/>) when it returns a view; this decorator of MVC's
/// <see cref="IRazorPageActivator"/> then sets <see cref="IRazorPage.Layout"/> on the first page activated that is not a
/// <c>_ViewStart</c> — the main view, activated after the view starts assigned their layout and before its own body
/// runs (partials and layouts are activated later), so a view that assigns <c>Layout</c> itself still wins — and
/// clears the mark. A request nothing marked (admin screens, code routes, Razor Pages) is left alone.
/// </summary>
public sealed class CmsLayoutPageActivator : IRazorPageActivator
{
    /// <summary>The <c>HttpContext.Items</c> key of the pending layout path.</summary>
    public const string PendingLayoutItemKey = "CMS:PendingLayout";

    private const string ViewStartFileName = "_ViewStart.cshtml";

    private readonly IRazorPageActivator _inner;

    public CmsLayoutPageActivator(IRazorPageActivator inner)
    {
        _inner = inner ?? throw new ArgumentNullException(nameof(inner));
    }

    /// <summary>Marks the request so its main view renders in the layout at <paramref name="layoutPath"/>.</summary>
    public static void Mark(HttpContext httpContext, string layoutPath)
    {
        ArgumentNullException.ThrowIfNull(httpContext);
        ArgumentException.ThrowIfNullOrWhiteSpace(layoutPath);
        httpContext.Items[PendingLayoutItemKey] = layoutPath;
    }

    public void Activate(IRazorPage page, ViewContext context)
    {
        _inner.Activate(page, context);

        var items = context?.HttpContext?.Items;
        if (page == null || items?[PendingLayoutItemKey] is not string layoutPath)
            return;

        if (page.Path?.EndsWith(ViewStartFileName, StringComparison.OrdinalIgnoreCase) == true)
            return;

        items.Remove(PendingLayoutItemKey);
        page.Layout = layoutPath;
    }
}
