using Microsoft.Extensions.DependencyInjection;

using WebWayCMS.Data.Services.Permissions;

namespace WebWayCMS.Controllers.Admin.Handlers;

/// <summary>
/// Whether an admin list row offers an action (Publish, Unpublish, Delete): the current user may use its permission on
/// the row's item (<see cref="IContentPermissionFilters.AllowsAsync"/>, decided once per type and request). The action
/// itself is still checked when posted; without the filters, or for a row whose id is not a node id, it is offered.
/// </summary>
public static class AdminRowRights
{
    public static async Task<bool> AllowsAsync(
        IServiceProvider services, string contentType, string permission, string id, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(services);
        var filters = services.GetService<IContentPermissionFilters>();
        return filters == null || !Guid.TryParse(id, out var nodeId) || await filters.AllowsAsync(contentType, permission, nodeId, ct);
    }
}
