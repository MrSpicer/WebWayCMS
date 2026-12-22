using Microsoft.AspNetCore.Mvc;

using WebWayCMS.Accounts;
using WebWayCMS.Accounts.Permissions;
using WebWayCMS.Attributes;
using WebWayCMS.ContentZones;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Permissions;
using WebWayCMS.Data.Services.Users;
using WebWayCMS.Models.Users;

namespace WebWayCMS.ViewComponents;

/// <summary>
/// Role management widget (Admin only): every role with its member count, and forms to create, rename and
/// delete custom roles (built-in Admin / Editor / User are fixed; a role with members can't be deleted). Only
/// the admin and zone-editor views ship, so it renders nothing on a public page or for anyone but an Admin. It
/// steps aside on a widget route, such as the Users widget's management screen on the same page.
/// </summary>
[ContentZoneComponent(
    DisplayName = "User Roles",
    Description = "Lists roles with their member counts; creates, renames and deletes custom roles.",
    Category = "Users",
    IconClass = "fa-user-tag",
    Order = 2
)]
public class UserRolesViewComponent : WidgetViewComponent
{
    private readonly IUserAdminService _users;
    private readonly IPermissionRuleAdmin? _rules;

    public UserRolesViewComponent(IUserAdminService users, IPermissionRuleAdmin? rules = null)
    {
        _users = users ?? throw new ArgumentNullException(nameof(users));
        _rules = rules;
    }

    public async Task<IViewComponentResult> InvokeAsync()
    {
        var mode = RenderModeFor(null);
        if (mode == WidgetRenderMode.Edit)
            return ModeView((WidgetConfiguration?)null, new UserRolesViewModel());

        if (mode is not (WidgetRenderMode.Admin or WidgetRenderMode.AdminList) || !await IsAllowedAsync(AccountsPermissions.ManageRoles))
            return Content(string.Empty);

        // A widget route (e.g. the Users widget's edit/{userId} management screen) takes the page over.
        if (IsWidgetRouteRequest())
            return Content(string.Empty);

        var ct = HttpContext.RequestAborted;
        var roles = await _users.ListRolesAsync(ct);
        var listUrl = HttpContext.Request.Path.ToString();
        var currentUrl = HttpContext.Request.Path + HttpContext.Request.QueryString;
        // ?role= opens that role's permission matrix (a role, Signed-in users or Everyone).
        var role = Query("role");
        var permissions = _rules != null && role != null
            && (PermissionHolders.IsReserved(role) || roles.Any(r => string.Equals(r.Name, role, StringComparison.OrdinalIgnoreCase)))
                ? await PermissionsAsync(_rules, role, listUrl, currentUrl, ct)
                : null;
        return ModeView((WidgetConfiguration?)null, new UserRolesViewModel
        {
            Roles = roles,
            CurrentUrl = currentUrl,
            ListUrl = listUrl,
            Permissions = permissions,
        });
    }

    private async Task<RolePermissionsViewModel> PermissionsAsync(
        IPermissionRuleAdmin rules, string role, string listUrl, string currentUrl, CancellationToken ct)
    {
        var user = HttpContext.User;
        var matrix = await rules.GetMatrixAsync(user, role, UserManagementRoutes.ParseTab(Query("tab")),
            UserManagementRoutes.ParseScope(Query("scope")), ct);
        var (explainUser, explainPermission, explainTarget) = (Query("explainUser"), Query("explainPermission"), Query("explainTarget"));
        PermissionExplanation? explanation = null;
        if (explainPermission != null && PermissionCellValues.TryParseTarget(explainTarget, out var kind, out var key)
            && kind != PermissionTargetKind.Item && (kind != PermissionTargetKind.Field || key?.Contains('/') == true))
        {
            var request = await rules.RequestForAsync(explainPermission, kind, key, ct);
            explanation = await rules.ExplainAsync(user,
                new PermissionExplainSubject(explainUser == null ? matrix.RoleName : null, explainUser), request, ct);
        }
        return new RolePermissionsViewModel
        {
            Matrix = matrix,
            ListUrl = listUrl,
            CurrentUrl = currentUrl,
            ExplainUser = explainUser,
            ExplainPermission = explainPermission,
            ExplainTarget = explainTarget,
            Explanation = explanation,
        };
    }

    /// <summary>A query value, trimmed; null when missing or blank.</summary>
    private string? Query(string name)
        => HttpContext.Request.Query[name].ToString().Trim() is { Length: > 0 } value ? value : null;
}
