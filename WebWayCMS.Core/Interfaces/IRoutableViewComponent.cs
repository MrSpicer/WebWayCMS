using WebWayCMS.Attributes;
using WebWayCMS.Data.Models;

namespace WebWayCMS.Interfaces;

public interface IRoutableViewComponent
{
    string ComponentName { get; }

    /// <summary>
    /// The routes a zone item of this widget owns under its page's route. <paramref name="displayMode"/>
    /// is the item's effective display mode (a stored <see cref="WidgetDisplayMode.List"/> counts only
    /// when the widget supports lists), so a widget can register no routes for its list items — a list
    /// that claimed <c>{slug}</c> would answer every unknown URL under its page.
    /// </summary>
    Task<IReadOnlyList<CMSRouteDTO>> GenerateRoutesAsync(
        string parentRoute, Guid contentZoneItemNodeId, WidgetDisplayMode displayMode, CancellationToken ct);

    /// <summary>
    /// The route values this widget's item answers to per variant culture on its widget route, computed before the
    /// widget renders (so the page head knows the alternates even when the widget renders in a page layout zone after
    /// the head). <paramref name="routeValues"/> are the matched route's current values; null when the widget cannot
    /// determine them.
    /// </summary>
    Task<IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>>?> ResolveRouteAlternatesAsync(
        Guid contentZoneItemNodeId, IReadOnlyDictionary<string, string> routeValues, CancellationToken ct)
        => Task.FromResult<IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>>?>(null);
}
