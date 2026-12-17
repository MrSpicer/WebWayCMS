using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Routing;

using WebWayCMS.Controllers.Admin.Handlers;

namespace WebWayCMS.Admin.Variants;

/// <summary>
/// Screens with no translations (registries, CMS routes, the single-zone editor) ignore the selected variant and show
/// no language UI. Their handler declares <see cref="IAdminCrudHandler.IsCultureNeutral"/>.
/// </summary>
public static class AdminCultureNeutral
{
    /// <summary>The controller whose single-zone editor edits out-of-context zones (a culture-neutral system screen).</summary>
    private const string ContentZoneController = "AdminContentZone";
    private const string ContentZoneEditAction = "ZoneEdit";
    private const string AdminContentController = "AdminContent";
    private const string RegistryFormAction = "RegistryForm";

    /// <summary>True when the current request's route names a culture-neutral handler or the single-zone editor.</summary>
    public static bool IsNeutralRequest(HttpContext? http, IAdminHandlerRegistry? registry)
    {
        if (http == null || registry == null)
            return false;

        var action = http.GetEndpoint()?.Metadata.GetMetadata<ControllerActionDescriptor>();
        var routeValues = http.GetRouteData()?.Values ?? http.Request.RouteValues;
        return IsNeutralAction(action, routeValues, registry);
    }

    /// <summary>
    /// True when <paramref name="action"/> or <paramref name="routeValues"/> name a culture-neutral handler or the
    /// single-zone editor.
    /// </summary>
    public static bool IsNeutralAction(ActionDescriptor? action, RouteValueDictionary? routeValues, IAdminHandlerRegistry? registry)
    {
        if (registry == null)
            return false;

        if (action is ControllerActionDescriptor controller
            && string.Equals(controller.ControllerName, ContentZoneController, StringComparison.OrdinalIgnoreCase)
            && string.Equals(controller.ActionName, ContentZoneEditAction, StringComparison.OrdinalIgnoreCase))
            return true;

        // The widget configuration form renders "inherit from parent" choices from the edited variant's ancestors,
        // so it follows the selected culture/segment even though the widgets registration screen is neutral.
        if (action is ControllerActionDescriptor adminContent
            && string.Equals(adminContent.ControllerName, AdminContentController, StringComparison.OrdinalIgnoreCase)
            && string.Equals(adminContent.ActionName, RegistryFormAction, StringComparison.OrdinalIgnoreCase))
            return false;

        return IsNeutralRoute(routeValues, registry);
    }

    /// <summary>True when <paramref name="routeValues"/> name a culture-neutral handler or the single-zone editor.</summary>
    public static bool IsNeutralRoute(RouteValueDictionary? routeValues, IAdminHandlerRegistry? registry)
    {
        if (routeValues == null || registry == null)
            return false;

        if (routeValues.TryGetValue("contentType", out var contentType)
            && contentType is string key
            && registry.GetHandler(key) is { IsCultureNeutral: true })
            return true;

        return string.Equals(routeValues["controller"] as string, ContentZoneController, StringComparison.OrdinalIgnoreCase)
            && string.Equals(routeValues["action"] as string, ContentZoneEditAction, StringComparison.OrdinalIgnoreCase);
    }
}
