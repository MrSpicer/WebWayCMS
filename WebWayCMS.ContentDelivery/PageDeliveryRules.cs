using System.Reflection;

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.Options;

using WebWayCMS.Controllers;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;
using WebWayCMS.Pages;

namespace WebWayCMS.ContentDelivery;

/// <summary>
/// Which published pages the API returns. A page such as the admin's own is protected by its controller, which reading the
/// store passes by, so a page is left out when its page type asks for a sign-in, or its URL is an admin path.
/// </summary>
internal sealed class PageDeliveryRules
{
    private readonly IPageControllerRegistry _pageTypes;
    private readonly ICMSRouteRegistry _routes;
    private readonly AdminPathOptions _adminPaths;

    public PageDeliveryRules(IPageControllerRegistry pageTypes, ICMSRouteRegistry routes, IOptions<AdminPathOptions> adminPaths)
    {
        _pageTypes = pageTypes ?? throw new ArgumentNullException(nameof(pageTypes));
        _routes = routes ?? throw new ArgumentNullException(nameof(routes));
        _adminPaths = (adminPaths ?? throw new ArgumentNullException(nameof(adminPaths))).Value;
    }

    /// <summary>The <paramref name="pages"/> the API may return, in order.</summary>
    public async Task<IReadOnlyList<PageDTO>> DeliveredAsync(IEnumerable<PageDTO> pages, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(pages);
        var adminPages = (await _routes.GetActiveRoutesAsync(ct))
            .Where(r => _adminPaths.Covers(r.Pattern))
            .Select(r => r.OwningContentNodeId)
            .ToHashSet();
        var delivered = new List<PageDTO>();
        foreach (var page in pages)
        {
            if (!adminPages.Contains(page.Version.NodeId)
                && await _pageTypes.GetByNameAsync(page.ControllerName, ct) is { } pageType
                && IsPublic(pageType.ControllerType))
                delivered.Add(page);
        }
        return delivered;
    }

    /// <summary>
    /// Whether anyone may open the controller's pages: neither it nor its Index action has an authorization attribute. False for a
    /// controller this host does not have (registered as a plain object), whose attributes nobody can read.
    /// </summary>
    internal static bool IsPublic(Type controller)
    {
        ArgumentNullException.ThrowIfNull(controller);
        if (controller == typeof(object))
            return false;
        return controller.GetMethods(BindingFlags.Public | BindingFlags.Instance)
            .Where(m => m.Name is "Index" or "IndexAsync")
            .Cast<MemberInfo>()
            .Prepend(controller)
            .SelectMany(m => m.GetCustomAttributes(inherit: true))
            .All(a => a is not (IAuthorizeData or IAuthorizationFilter or IAsyncAuthorizationFilter or AdminHostOnlyAttribute));
    }
}
