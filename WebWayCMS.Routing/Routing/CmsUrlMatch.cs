using WebWayCMS.Data.Models;
using WebWayCMS.Pages;

namespace WebWayCMS.Routing;

/// <summary>What a path of the site serves (<see cref="ICmsUrlMatcher.MatchAsync"/>).</summary>
/// <param name="Route">The matched route: a page's, one a widget on the page registered, or a code route.</param>
/// <param name="ControllerName">The controller that serves it.</param>
/// <param name="Action">The controller's action.</param>
/// <param name="RouteValues">The values of the route's parameters.</param>
public sealed record CmsUrlMatch(
    CMSRouteDTO Route, string ControllerName, string Action, IReadOnlyDictionary<string, object?> RouteValues)
{
    /// <summary>The page the route belongs to; null for a code route and for a route that names no page.</summary>
    public PageDTO? Page { get; init; }

    /// <summary>The page the route names that is not there for this visitor: nothing is served, whatever the other members say.</summary>
    public Guid? MissingPageNodeId { get; init; }

    /// <summary>The page type; null for a code route.</summary>
    public PageControllerInfo? PageType { get; init; }

    /// <summary>The page's settings, typed by the page type; null when it has none.</summary>
    public object? Configuration { get; init; }
}
