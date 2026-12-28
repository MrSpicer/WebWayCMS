using System.Security.Claims;

using WebWayCMS.Accounts.Permissions;
using WebWayCMS.Data.Services.Permissions;

namespace WebWayCMS.Accounts.Navigation;

/// <summary>
/// A link a module adds to the account pages' side menu, to its own page in <c>Areas/Identity/Pages/Account/Manage</c>.
/// </summary>
/// <param name="Page">The page's name, without path (<c>ApiTokens</c>).</param>
/// <param name="Text">The English text; its translation comes from any package's resource.</param>
/// <param name="Permission">Only users this named permission is allowed to on the current site see it; everyone when null.</param>
public sealed record AccountNavLink(string Page, string Text, string? Permission = null)
{
    /// <summary>Only users allowed any one of these permissions see the link; no limit when null, nobody when empty.</summary>
    public IReadOnlyList<string>? AnyPermission { get; init; }

    /// <summary>Whether <paramref name="user"/> sees the link; without the permission service only a link without limits is shown.</summary>
    public async Task<bool> IsShownToAsync(ClaimsPrincipal? user, IPermissionService? permissions, CancellationToken ct = default)
        => (Permission == null || await permissions.AllowsAnyAsync(user, [Permission], ct))
           && (AnyPermission == null || await permissions.AllowsAnyAsync(user, AnyPermission, ct));
}
