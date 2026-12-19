using System.Security.Claims;

using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Data.Services.Tenancy;

namespace WebWayCMS.Data.Services.Users;

/// <summary>
/// Replaces the role claims carried by a principal (cookie or MCP token) with the effective roles of the user's
/// grants for the request's site: system-wide, the site's tenant, and the site itself. Runs once per request and
/// returns a copy, never mutating the original principal.
/// </summary>
public sealed class SiteRoleClaimsTransformation : IClaimsTransformation
{
    private static readonly object ItemKey = new();
    private readonly AccountsDbContext _context;
    private readonly ISiteContext _siteContext;
    private readonly ITenantContext _tenantContext;
    private readonly IHttpContextAccessor _httpContextAccessor;

    public SiteRoleClaimsTransformation(
        AccountsDbContext context,
        ISiteContext siteContext,
        ITenantContext tenantContext,
        IHttpContextAccessor httpContextAccessor)
    {
        _context = context ?? throw new ArgumentNullException(nameof(context));
        _siteContext = siteContext ?? throw new ArgumentNullException(nameof(siteContext));
        _tenantContext = tenantContext ?? throw new ArgumentNullException(nameof(tenantContext));
        _httpContextAccessor = httpContextAccessor ?? throw new ArgumentNullException(nameof(httpContextAccessor));
    }

    public async Task<ClaimsPrincipal> TransformAsync(ClaimsPrincipal principal)
    {
        ArgumentNullException.ThrowIfNull(principal);
        if (principal.Identity?.IsAuthenticated != true)
            return principal;

        var http = _httpContextAccessor.HttpContext;
        var userId = principal.FindFirstValue(ClaimTypes.NameIdentifier);
        var cacheKey = $"{principal.Identity?.AuthenticationType}:{userId}:{principal.FindFirstValue("wwc:token_id")}";
        if (http?.Items[ItemKey] is Dictionary<string, ClaimsPrincipal> cached && cached.TryGetValue(cacheKey, out var hit))
            return hit;

        var roles = new List<string>();
        var isSystemAdmin = false;
        if (!string.IsNullOrEmpty(userId))
        {
            Guid? siteId;
            try
            {
                siteId = _siteContext.SiteId;
            }
            catch (InvalidOperationException)
            {
                siteId = null;
            }
            var tenantId = _tenantContext.TenantId;
            var grants = await _context.Set<SiteGrantDTO>().AsNoTracking()
                .Where(g => g.UserId == userId
                    && (g.Scope == SiteGrantScope.System
                        || (g.Scope == SiteGrantScope.Tenant && g.ScopeId == tenantId)
                        || (siteId != null && g.Scope == SiteGrantScope.Site && g.ScopeId == siteId)))
                .Select(g => new { g.RoleName, g.Scope })
                .Distinct()
                .ToListAsync();
            roles = grants.Select(g => g.RoleName).Distinct().ToList();
            isSystemAdmin = grants.Any(g => g.Scope == SiteGrantScope.System && g.RoleName == UserProfileRules.AdminRole);
        }

        var identities = principal.Identities
            .Select(identity => new ClaimsIdentity(
                identity.Claims.Where(claim => claim.Type != identity.RoleClaimType && claim.Type != ClaimTypes.Role),
                identity.AuthenticationType,
                identity.NameClaimType,
                identity.RoleClaimType))
            .ToList();
        var result = new ClaimsPrincipal(identities);
        var target = identities.FirstOrDefault();
        if (target != null)
        {
            foreach (var role in roles)
                target.AddClaim(new Claim(target.RoleClaimType, role));
            if (isSystemAdmin)
                target.AddClaim(new Claim("wwc:system_admin", "true"));
        }

        if (http != null)
        {
            if (http.Items[ItemKey] is not Dictionary<string, ClaimsPrincipal> cache)
                http.Items[ItemKey] = cache = new Dictionary<string, ClaimsPrincipal>(StringComparer.Ordinal);
            cache[cacheKey] = result;
        }
        return result;
    }
}
