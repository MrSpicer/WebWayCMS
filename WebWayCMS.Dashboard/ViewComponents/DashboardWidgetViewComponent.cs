using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;

using WebWayCMS.Attributes;
using WebWayCMS.ContentZones;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Permissions;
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
    /// <summary>
    /// The widget item's configuration, as the zone passes it (the item's <c>ComponentPropertiesJson</c> bound
    /// to its <c>ConfigurationType</c>, or an empty object for a widget that declares none). Only a widget with
    /// a configuration type reads it.
    /// </summary>
    public async Task<IViewComponentResult> InvokeAsync(object? config = null)
    {
        // A widget that declares no configuration type is handed an empty anonymous object, not a
        // WidgetConfiguration: pass null to the mode machinery in that case, exactly as before.
        var widgetConfig = config as WidgetConfiguration;
        var mode = RenderModeFor(widgetConfig);

        // The zone editor shows a description card; it never loads the figures.
        if (mode == WidgetRenderMode.Edit)
            return ModeView(widgetConfig, (object?)null);

        if (mode != WidgetRenderMode.Admin || !await IsAllowedAsync(KernelPermissions.UseAdmin))
            return Content(string.Empty);

        var dashboard = HttpContext.RequestServices.GetService<IDashboardModel>();
        if (dashboard == null)
            return Content(string.Empty);

        return ModeView(widgetConfig, await LoadAsync(dashboard, config, HttpContext.RequestAborted));
    }

    /// <summary>Loads this widget's view model; <paramref name="config"/> is the widget item's configuration.</summary>
    protected abstract Task<object> LoadAsync(IDashboardModel dashboard, object? config, CancellationToken ct);
}
