using Microsoft.AspNetCore.WebUtilities;

using WebWayCMS.Accounts.Permissions;
using WebWayCMS.Data.Models;

using WebWayCMS.Data.Services.Users;

namespace WebWayCMS.Models.Users;

/// <summary>Where the user-management forms post (<c>AdminUserManagementController</c>).</summary>
public static class UserManagementRoutes
{
    public const string ActionBase = "/wadmin/usermanagement";

    /// <summary>The Users page's URL in the CMS's own seed content, where a form post with no return URL lands.</summary>
    public const string UsersPagePath = "/wadmin/users";

    /// <summary>The Roles page's URL in the CMS's own seed content, where a role form post with no return URL lands.</summary>
    public const string RolesPagePath = "/wadmin/roles";

    /// <summary>The literal segment before the user id in the Users widget's route (<c>edit/{userId:guid}</c>).</summary>
    public const string DetailSegment = "edit";

    public static string Action(string action) => $"{ActionBase}/{action}";

    /// <summary>A user's management screen under the Users page at <paramref name="listUrl"/>.</summary>
    public static string DetailUrl(string listUrl, string userId) => $"{listUrl.TrimEnd('/')}/{DetailSegment}/{userId}";

    /// <summary>The list URL with its filters and offset (unset ones left out).</summary>
    public static string ListUrl(string listUrl, string? role, UserStatus? status, int skip)
    {
        var query = new Dictionary<string, string?>();
        if (!string.IsNullOrWhiteSpace(role))
            query["role"] = role;
        if (status != null)
            query["status"] = status.Value.ToString().ToLowerInvariant();
        if (skip > 0)
            query["skip"] = skip.ToString(System.Globalization.CultureInfo.InvariantCulture);
        var path = string.IsNullOrEmpty(listUrl) ? "/" : listUrl;
        return QueryHelpers.AddQueryString(path, query);
    }

    /// <summary>A role's permission matrix on the roles page <paramref name="listUrl"/>: one tab at one scope.</summary>
    public static string RolePermissionsUrl(
        string listUrl, string role, PermissionMatrixTab tab = PermissionMatrixTab.ContentTypes,
        PermissionRuleScope scope = PermissionRuleScope.Site)
    {
        var query = new Dictionary<string, string?> { ["role"] = role };
        if (tab != PermissionMatrixTab.ContentTypes)
            query["tab"] = tab.ToString().ToLowerInvariant();
        if (scope != PermissionRuleScope.Site)
            query["scope"] = ScopeName(scope);
        return QueryHelpers.AddQueryString(string.IsNullOrEmpty(listUrl) ? "/" : listUrl, query);
    }

    /// <summary>The matrix tab a <c>tab</c> query value names; Content types for anything else.</summary>
    public static PermissionMatrixTab ParseTab(string? value)
        => Enum.TryParse<PermissionMatrixTab>(value, ignoreCase: true, out var tab) && Enum.IsDefined(tab) && !int.TryParse(value, out _)
            ? tab
            : PermissionMatrixTab.ContentTypes;

    /// <summary>The scope a <c>scope</c> query value names (<c>site</c>, <c>tenant</c>, <c>global</c>); the site for anything else.</summary>
    public static PermissionRuleScope ParseScope(string? value) => value?.Trim().ToLowerInvariant() switch
    {
        "tenant" => PermissionRuleScope.Tenant,
        "global" => PermissionRuleScope.System,
        _ => PermissionRuleScope.Site,
    };

    /// <summary>The query value of a scope: <c>site</c>, <c>tenant</c> or <c>global</c>.</summary>
    public static string ScopeName(PermissionRuleScope scope) => scope switch
    {
        PermissionRuleScope.System => "global",
        PermissionRuleScope.Tenant => "tenant",
        _ => "site",
    };
}
