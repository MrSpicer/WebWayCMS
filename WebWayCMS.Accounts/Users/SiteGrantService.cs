using System.Security.Claims;

using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;

namespace WebWayCMS.Data.Services.Users;

/// <inheritdoc cref="ISiteGrantService"/>
public sealed class SiteGrantService : ISiteGrantService
{
    private readonly AccountsDbContext _context;

    public SiteGrantService(AccountsDbContext context)
        => _context = context ?? throw new ArgumentNullException(nameof(context));

    public async Task<bool> IsSystemAdminAsync(ClaimsPrincipal? user, CancellationToken ct = default)
    {
        if (UserId(user) is not { } id)
            return false;
        if (await _context.Set<SiteGrantDTO>().AsNoTracking().AnyAsync(
                g => g.UserId == id && g.Scope == SiteGrantScope.System && g.RoleName == UserProfileRules.AdminRole, ct))
            return true;
        return await LegacyAdminAsync(id, ct);
    }

    public async Task<bool> IsSiteAdminAsync(ClaimsPrincipal? user, Guid siteId, Guid? tenantId, CancellationToken ct = default)
    {
        if (await IsSystemAdminAsync(user, ct))
            return true;
        if (UserId(user) is not { } id)
            return false;
        var grants = _context.Set<SiteGrantDTO>().AsNoTracking()
            .Where(g => g.UserId == id && g.RoleName == UserProfileRules.AdminRole
                && (g.Scope == SiteGrantScope.System
                    || (g.Scope == SiteGrantScope.Site && g.ScopeId == siteId)
                    || (tenantId != null && g.Scope == SiteGrantScope.Tenant && g.ScopeId == tenantId)));
        return await grants.AnyAsync(ct);
    }

    public async Task<IReadOnlyList<SiteGrantDTO>> ListForSiteAsync(Guid siteId, Guid? tenantId, CancellationToken ct = default)
        => await _context.Set<SiteGrantDTO>().AsNoTracking()
            .Where(g => g.Scope == SiteGrantScope.System
                || (g.Scope == SiteGrantScope.Site && g.ScopeId == siteId)
                || (tenantId != null && g.Scope == SiteGrantScope.Tenant && g.ScopeId == tenantId))
            .OrderBy(g => g.UserId).ThenBy(g => g.RoleName)
            .ToListAsync(ct);

    public async Task<IReadOnlyList<Guid>> VisibleSiteIdsAsync(
        ClaimsPrincipal? user, IReadOnlyList<Guid> allSiteIds, Func<Guid, Guid?> tenantOfSite, CancellationToken ct = default)
    {
        if (await IsSystemAdminAsync(user, ct))
            return allSiteIds;
        if (UserId(user) is not { } id)
            return [];
        var grants = await _context.Set<SiteGrantDTO>().AsNoTracking().Where(g => g.UserId == id).ToListAsync(ct);
        return allSiteIds.Where(site => grants.Any(g =>
            g.Scope == SiteGrantScope.System
            || (g.Scope == SiteGrantScope.Site && g.ScopeId == site)
            || (g.Scope == SiteGrantScope.Tenant && g.ScopeId == tenantOfSite(site)))).ToList();
    }

    public async Task<(bool Success, string? ErrorMessage)> SetGrantsAsync(
        string userId, IReadOnlyCollection<string> roles, SiteGrantScope scope, Guid? scopeId, CancellationToken ct = default)
    {
        if (await _context.Set<IdentityUser>().AsNoTracking().AllAsync(u => u.Id != userId, ct))
            return (false, "User not found.");
        var names = roles.Where(r => !string.IsNullOrWhiteSpace(r)).Select(r => r.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var normalized = names.Select(n => n.ToUpperInvariant()).ToList();
        var known = await _context.Set<IdentityRole>().AsNoTracking()
            .Where(r => normalized.Contains(r.NormalizedName!)).Select(r => r.Name!).ToListAsync(ct);
        foreach (var name in names)
        {
            if (!known.Contains(name, StringComparer.OrdinalIgnoreCase))
                return (false, $"Role '{name}' does not exist.");
        }
        var existing = await _context.Set<SiteGrantDTO>().Where(g => g.UserId == userId && g.Scope == scope
            && (g.ScopeId == scopeId || (g.ScopeId == null && scopeId == null))).ToListAsync(ct);
        _context.Set<SiteGrantDTO>().RemoveRange(existing);
        foreach (var role in known)
        {
            _context.Set<SiteGrantDTO>().Add(new SiteGrantDTO
            {
                Id = Guid.NewGuid(),
                UserId = userId,
                RoleName = role,
                Scope = scope,
                ScopeId = scopeId
            });
        }
        await _context.SaveChangesAsync(ct);
        return (true, null);
    }

    private static string? UserId(ClaimsPrincipal? user) => user?.FindFirstValue(ClaimTypes.NameIdentifier);

    private async Task<bool> LegacyAdminAsync(string userId, CancellationToken ct)
    {
        var admin = await _context.Set<IdentityRole>().AsNoTracking()
            .Where(r => r.NormalizedName == UserProfileRules.AdminRole.ToUpperInvariant())
            .Select(r => r.Id).FirstOrDefaultAsync(ct);
        return admin != null && await _context.Set<IdentityUserRole<string>>().AsNoTracking()
            .AnyAsync(ur => ur.UserId == userId && ur.RoleId == admin, ct);
    }
}
