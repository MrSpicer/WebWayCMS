using WebWayCMS.Accounts.Permissions;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Permissions;
using WebWayCMS.Models.ContentZone;

namespace WebWayCMS.Controllers.Admin.Handlers;

/// <summary>
/// The columns of an item's permission grid: the permissions usually set on one item. The rest are on its Permissions screen.
/// </summary>
public static class ItemPermissionColumns
{
    public const string ZoneContentType = "contentzones";
    public const string AddWidgetsName = "Add widgets";

    /// <summary>
    /// The columns for an item of <paramref name="contentType"/>. A zone, and a widget that holds zones
    /// (<paramref name="hasChildren"/>), also gets "Add widgets". A zone's columns are asked for the widgets in it, because the
    /// zone itself is never checked. View is asked for published content: what a visitor gets.
    /// </summary>
    public static IReadOnlyList<ItemPermissionColumn> For(string contentType, bool hasChildren)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(contentType);
        var isZone = Is(contentType, ZoneContentType);
        var childType = isZone ? ZoneItemComponentDescriber.ItemContentType : null;
        var columns = new List<ItemPermissionColumn>
        {
            new(ContentPermissions.All, PermissionRuleAdmin.AllPermissionsName),
            new(ContentPermissions.View, NameOf(ContentPermissions.View), childType, ContentVersionState.Published),
        };
        if (isZone || (hasChildren && Is(contentType, ZoneItemComponentDescriber.ItemContentType)))
            columns.Add(new(ContentPermissions.Create, AddWidgetsName, ZoneItemComponentDescriber.ItemContentType));
        string[] rest = [ContentPermissions.Edit, ContentPermissions.Move, ContentPermissions.Publish, ContentPermissions.Restore];
        columns.AddRange(rest.Select(p => new ItemPermissionColumn(p, NameOf(p), childType)));
        return columns;
    }

    private static bool Is(string contentType, string other) => string.Equals(contentType, other, StringComparison.OrdinalIgnoreCase);

    private static string NameOf(string permission) => ContentPermissions.Definitions.First(d => d.Key == permission).DisplayName;
}
