using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

using WebWayCMS.Accounts;
using WebWayCMS.Data.Services.Permissions;

namespace WebWayCMS.Controllers.Admin.Handlers;

/// <summary>
/// The link to an item's Permissions screen, shown in the item's row menu and its page header to who may manage roles.
/// Whether the user may is asked once per request.
/// </summary>
public static class ItemPermissionsLink
{
    /// <summary>The request item that holds whether the user may manage roles.</summary>
    public const string MayManageItemKey = "wwc:may-manage-roles";

    /// <summary>
    /// The item's Permissions screen when <paramref name="contentType"/> (else the request's <c>{contentType}</c> route value)
    /// is a content type and the user may manage roles; else null.
    /// </summary>
    public static async Task<string?> UrlAsync(HttpContext http, IUrlHelper url, Guid nodeId, string? contentType = null)
    {
        ArgumentNullException.ThrowIfNull(http);
        ArgumentNullException.ThrowIfNull(url);
        contentType ??= http.GetRouteValue("contentType") as string;
        if (string.IsNullOrEmpty(contentType)
            || http.RequestServices.GetService<IAdminHandlerRegistry>()?.GetHandler(contentType) is not { IsContentType: true }
            || !await MayManageRolesAsync(http))
            return null;
        return url.Action("Index", "AdminContentPermissions", new { contentType, nodeId });
    }

    /// <summary>Whether the request's user may manage roles and permissions.</summary>
    public static async Task<bool> MayManageRolesAsync(HttpContext http)
    {
        ArgumentNullException.ThrowIfNull(http);
        if (http.Items[MayManageItemKey] is bool known)
            return known;
        var permissions = http.RequestServices.GetService<IPermissionService>();
        var allowed = permissions != null && await permissions.IsAllowedAsync(AccountsPermissions.ManageRoles, http.RequestAborted);
        http.Items[MayManageItemKey] = allowed;
        return allowed;
    }
}
