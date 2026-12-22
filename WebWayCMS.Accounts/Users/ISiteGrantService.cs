using System.Security.Claims;

using WebWayCMS.Data.Models;

namespace WebWayCMS.Data.Services.Users;

/// <summary>
/// Reads and writes scoped grants and tells whether a caller is a system or site Admin. A caller signed in with a limited API
/// token is never an Admin here.
/// </summary>
public interface ISiteGrantService
{
    Task<bool> IsSystemAdminAsync(ClaimsPrincipal? user, CancellationToken ct = default);
    Task<bool> IsSiteAdminAsync(ClaimsPrincipal? user, Guid siteId, Guid? tenantId, CancellationToken ct = default);

    /// <summary>Whether <paramref name="user"/> is a system Admin or an Admin of the whole tenant <paramref name="tenantId"/>.</summary>
    Task<bool> IsTenantAdminAsync(ClaimsPrincipal? user, Guid tenantId, CancellationToken ct = default);
    Task<IReadOnlyList<SiteGrantDTO>> ListForSiteAsync(Guid siteId, Guid? tenantId, CancellationToken ct = default);
    Task<IReadOnlyList<Guid>> VisibleSiteIdsAsync(ClaimsPrincipal? user, IReadOnlyList<Guid> allSiteIds, Func<Guid, Guid?> tenantOfSite, CancellationToken ct = default);
    Task<(bool Success, string? ErrorMessage)> SetGrantsAsync(string userId, IReadOnlyCollection<string> roles, SiteGrantScope scope, Guid? scopeId, CancellationToken ct = default);
}
