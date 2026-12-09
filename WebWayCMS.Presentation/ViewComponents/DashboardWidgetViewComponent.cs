using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;

using WebWayCMS.Attributes;
using WebWayCMS.ContentZones;
using WebWayCMS.Data.Models;
using WebWayCMS.Models.Dashboard;

namespace WebWayCMS.ViewComponents;

/// <summary>
/// Base of the /wadmin Dashboard widgets (category "Dashboard"): each renders one section of the Dashboard from
/// its <see cref="IDashboardModel"/> method. Only the admin and zone-editor views ship, and a widget renders nothing
/// on a public page or for anyone but an Admin (the Dashboard page itself is Admin-only).
/// </summary>
/// <remarks>
/// <see cref="IDashboardModel"/> is registered in admin mode only, so it is resolved from the request's services
/// rather than the constructor: on a rendering-only host the widget renders nothing instead of failing to build.
/// </remarks>
public abstract class DashboardWidgetViewComponent : WidgetViewComponent
{
    public async Task<IViewComponentResult> InvokeAsync()
    {
        var mode = RenderModeFor(null);

        // The zone editor shows a description card; it never loads the figures.
        if (mode == WidgetRenderMode.Edit)
            return ModeView((WidgetConfiguration?)null, (object?)null);

        if (mode != WidgetRenderMode.Admin || !HttpContext.User.IsInRole(UserProfileRules.AdminRole))
            return Content(string.Empty);

        var dashboard = HttpContext.RequestServices.GetService<IDashboardModel>();
        if (dashboard == null)
            return Content(string.Empty);

        return ModeView((WidgetConfiguration?)null, await LoadAsync(dashboard, HttpContext.RequestAborted));
    }

    /// <summary>Loads this widget's view model.</summary>
    protected abstract Task<object> LoadAsync(IDashboardModel dashboard, CancellationToken ct);
}
