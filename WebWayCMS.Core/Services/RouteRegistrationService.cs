using System.Text.Json;

using WebWayCMS.Attributes;
using WebWayCMS.ContentZones;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.Variants;
using WebWayCMS.Forms;
using WebWayCMS.Interfaces;
using WebWayCMS.Models.ContentZone;

namespace WebWayCMS.Services;

public sealed class RouteRegistrationService : IRouteRegistrationService
{
    private readonly ICMSRouteService _routeService;
    private readonly IEnumerable<IRoutableViewComponent> _routableWidgets;
    private readonly IWidgetRegistry _widgetRegistry;
    private readonly IContentVariantScope _variantScope;

    /// <summary>The culture the routes belong to (the ambient write variant), <c>""</c> for the default culture.</summary>
    private string Culture => _variantScope.Current.Culture;

    public RouteRegistrationService(
        ICMSRouteService routeService,
        IEnumerable<IRoutableViewComponent> routableWidgets,
        IWidgetRegistry widgetRegistry,
        IContentVariantScope? variantScope = null)
    {
        _routeService = routeService ?? throw new ArgumentNullException(nameof(routeService));
        _routableWidgets = routableWidgets ?? throw new ArgumentNullException(nameof(routableWidgets));
        _widgetRegistry = widgetRegistry ?? throw new ArgumentNullException(nameof(widgetRegistry));
        _variantScope = variantScope ?? new ContentVariantScope();
    }

    public async Task<(bool Success, string? ErrorMessage)> RegisterContentRoutesAsync(
        IRoutableContent content, string routePattern, string controllerName,
        Guid contentNodeId, string? navigationName = null, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(routePattern))
            return (true, null);

        var defaults = new Dictionary<string, string>
        {
            { "controller", controllerName },
            { "action", "Index" }
        };

        var route = new CMSRouteDTO
        {
            Pattern = routePattern,
            Culture = Culture,
            // Callers seed this from a content title, which allows far more characters than the
            // column stores. Truncating here keeps an over-long title from failing the insert —
            // which UpsertAsync can only report as a (nonexistent) route-pattern collision.
            NavigationName = TruncateNavigationName(navigationName),
            DefaultsJson = JsonSerializer.Serialize(defaults),
            DataTokensJson = JsonSerializer.Serialize(new Dictionary<string, string>
            {
                { "RouteContentType", content.RouteContentType }
            }),
            OwningContentNodeId = contentNodeId,
            OwningContentType = content.RouteContentType
        };

        var result = await _routeService.UpsertAsync(route, ct);
        return (result.Success, result.ErrorMessage);
    }

    private static string? TruncateNavigationName(string? navigationName)
        => navigationName is { Length: > CMSRouteDTO.NavigationNameMaxLength }
            ? navigationName[..CMSRouteDTO.NavigationNameMaxLength]
            : navigationName;

    public async Task UnregisterContentRoutesAsync(Guid contentNodeId, CancellationToken ct = default)
        // One culture only, the default culture included (""): another language's URL for the same owner is a
        // separate projection and stays. Deleting every culture here would make a translation go dark on a
        // default-culture unpublish/rebuild until it was republished.
        => await _routeService.DeleteByOwningContentInCultureAsync(contentNodeId, Culture, ct);

    public async Task<(bool Success, string? ErrorMessage)> RegisterWidgetRoutesAsync(
        IRoutableViewComponent widget, Guid contentZoneItemNodeId, string parentRoute,
        string parentDefaultsJson, Guid parentPageNodeId, WidgetDisplayMode displayMode, CancellationToken ct = default)
    {
        var widgetRoutes = await widget.GenerateRoutesAsync(parentRoute, contentZoneItemNodeId, displayMode, ct);

        // A widget's route set is fully recomputed on each registration, so sweep the owner's existing
        // rows first — otherwise a rename/reparent leaves stale patterns behind. Only this culture's rows:
        // another language's URL for the same widget is untouched.
        await _routeService.DeleteByOwningContentInCultureAsync(contentZoneItemNodeId, Culture, ct);

        var parentDefaults = TryDeserialize<Dictionary<string, string>>(parentDefaultsJson)
            ?? new Dictionary<string, string>();

        foreach (var widgetRoute in widgetRoutes)
        {
            widgetRoute.Pattern = NormalizeWidgetPattern(parentRoute, widgetRoute.Pattern);
            widgetRoute.Culture = Culture;

            var mergedDefaults = new Dictionary<string, string>(parentDefaults);
            var routeDefaults = TryDeserialize<Dictionary<string, string>>(widgetRoute.DefaultsJson)
                ?? new Dictionary<string, string>();
            foreach (var kvp in routeDefaults)
                mergedDefaults[kvp.Key] = kvp.Value;
            widgetRoute.DefaultsJson = JsonSerializer.Serialize(mergedDefaults);

            var dataTokens = TryDeserialize<Dictionary<string, string>>(widgetRoute.DataTokensJson)
                ?? new Dictionary<string, string>();
            dataTokens["ParentPageNodeId"] = parentPageNodeId.ToString();
            widgetRoute.DataTokensJson = JsonSerializer.Serialize(dataTokens);

            widgetRoute.OwningContentNodeId = contentZoneItemNodeId;
            widgetRoute.OwningContentType ??= widget.ComponentName + "Widget";

            var result = await _routeService.UpsertAsync(widgetRoute, ct);
            if (!result.Success)
                return (false, result.ErrorMessage);
        }

        return (true, null);
    }

    public async Task<(bool Success, string? ErrorMessage)> TryRegisterWidgetRoutesAsync(
        string componentName, Guid contentZoneItemNodeId, Guid? parentPageNodeId,
        bool isActive, string? metadataJson, CancellationToken ct = default)
    {
        if (!isActive)
        {
            // Only this culture's rows: removing a widget in one language must not take a translation's URL.
            await _routeService.DeleteByOwningContentInCultureAsync(contentZoneItemNodeId, Culture, ct);
            return (true, null);
        }

        if (!parentPageNodeId.HasValue)
            return (true, null);

        var widget = _routableWidgets.FirstOrDefault(w =>
            string.Equals(w.ComponentName, componentName, StringComparison.OrdinalIgnoreCase));
        if (widget == null)
            return (true, null);

        var pageRoutes = await _routeService.GetByOwningContentAsync(parentPageNodeId.Value, ct);
        // The page's URL in this culture, else the default culture's (the translation's fallback URL).
        var pageRoute = pageRoutes.FirstOrDefault(r => r.Culture == Culture)
                        ?? pageRoutes.FirstOrDefault(r => r.Culture.Length == 0)
                        ?? pageRoutes.FirstOrDefault();
        if (pageRoute == null)
            return (true, null);

        return await RegisterWidgetRoutesAsync(
            widget, contentZoneItemNodeId, pageRoute.Pattern, pageRoute.DefaultsJson,
            parentPageNodeId.Value, await EffectiveDisplayModeAsync(componentName, metadataJson, ct), ct);
    }

    /// <summary>The display mode the item renders, and so routes, in (see <see cref="WidgetMetadataJson.EffectiveDisplayMode"/>).</summary>
    private async Task<WidgetDisplayMode> EffectiveDisplayModeAsync(string componentName, string? metadataJson, CancellationToken ct)
        => WidgetMetadataJson.EffectiveDisplayMode(metadataJson, await _widgetRegistry.GetByNameAsync(componentName, ct));

    private static string NormalizeWidgetPattern(string parentRoute, string widgetPattern)
    {
        parentRoute = parentRoute.TrimEnd('/');
        if (!widgetPattern.StartsWith('/'))
            widgetPattern = "/" + widgetPattern;
        var fullPattern = parentRoute.Length == 0 ? widgetPattern : parentRoute + widgetPattern;
        return NormalizePattern(fullPattern);
    }

    private static string NormalizePattern(string pattern)
    {
        if (string.IsNullOrWhiteSpace(pattern))
            return "/";

        pattern = pattern.Trim().ToLowerInvariant();

        if (!pattern.StartsWith('/'))
            pattern = "/" + pattern;

        if (pattern.Length > 1 && pattern.EndsWith('/'))
            pattern = pattern.TrimEnd('/');

        return pattern;
    }

    private static T? TryDeserialize<T>(string json) where T : class
    {
        if (string.IsNullOrWhiteSpace(json) || json == "{}")
            return null;
        try
        {
            return JsonSerializer.Deserialize<T>(json,
                CmsJson.CaseInsensitive);
        }
        catch
        {
            return null;
        }
    }
}
