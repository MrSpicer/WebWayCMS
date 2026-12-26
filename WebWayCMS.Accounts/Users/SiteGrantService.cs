using System.Security.Claims;

using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Permissions;

namespace WebWayCMS.Data.Services.Users;

/// <inheritdoc cref="ISiteGrantService"/>
public sealed class SiteGrantService : ISiteGrantService
{
    private readonly AccountsDbContext _context;

    private readonly IAccessChangeRecorder? _changes;

    public SiteGrantService(AccountsDbContext context, IAccessChangeRecorder? changes = null)
    {
        _context = context ?? throw new ArgumentNullException(nameof(context));
        _changes = changes;
    }

    public async Task<bool> IsSystemAdminAsync(ClaimsPrincipal? user, CancellationToken ct = default)
    {
        if (AdminId(user) is not { } id)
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
        if (AdminId(user) is not { } id)
            return false;
        var grants = _context.Set<SiteGrantDTO>().AsNoTracking()
            .Where(g => g.UserId == id && g.RoleName == UserProfileRules.AdminRole
                && (g.Scope == SiteGrantScope.System
                    || (g.Scope == SiteGrantScope.Site && g.ScopeId == siteId)
                    || (tenantId != null && g.Scope == SiteGrantScope.Tenant && g.ScopeId == tenantId)));
        return await grants.AnyAsync(ct);
    }

    public async Task<bool> IsTenantAdminAsync(ClaimsPrincipal? user, Guid tenantId, CancellationToken ct = default)
    {
        if (await IsSystemAdminAsync(user, ct))
            return true;
        if (AdminId(user) is not { } id)
            return false;
        return await _context.Set<SiteGrantDTO>().AsNoTracking().AnyAsync(g => g.UserId == id
            && g.RoleName == UserProfileRules.AdminRole && g.Scope == SiteGrantScope.Tenant && g.ScopeId == tenantId, ct);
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
        // A membership is installation-wide, so it is one of the user's roles at the system scope.
        var membershipsBefore = scope == SiteGrantScope.System ? await MembershipsAsync(userId, ct) : [];
        if (scope == SiteGrantScope.System && !known.Contains(UserProfileRules.AdminRole, StringComparer.OrdinalIgnoreCase)
            && await RemoveAdminMembershipAsync(userId, ct) is { } refused)
            return (false, refused);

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
        try
        {
            await _context.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            // A concurrent change of the same grants was saved first.
            _context.ChangeTracker.Clear();
            return (false, "The user's roles were changed at the same time. Try again.");
        }

        var before = existing.Select(g => g.RoleName).Concat(membershipsBefore).ToList();
        var after = scope == SiteGrantScope.System ? known.Concat(await MembershipsAsync(userId, ct)).ToList() : known;
        if (!AccessChange.SameRoles(before, after))
        {
            _changes?.Record(AccessChange.UserRoles(userId, scope switch
            {
                SiteGrantScope.System => PermissionRuleScope.System,
                SiteGrantScope.Tenant => PermissionRuleScope.Tenant,
                _ => PermissionRuleScope.Site,
            }, scopeId, before, after));
        }
        return (true, null);
    }

    /// <summary>The user's id, or null when there is none or they signed in with a limited API token (never an Admin).</summary>
    private static string? AdminId(ClaimsPrincipal? user)
        => user != null && PermissionSubject.From(user).IsLimited ? null : UserId(user);

    private static string? UserId(ClaimsPrincipal? user) => user?.FindFirstValue(ClaimTypes.NameIdentifier);

    /// <summary>The names of <paramref name="userId"/>'s role memberships.</summary>
    private async Task<List<string>> MembershipsAsync(string userId, CancellationToken ct)
        => await _context.Set<IdentityUserRole<string>>().AsNoTracking().Where(ur => ur.UserId == userId)
            .Join(_context.Set<IdentityRole>(), ur => ur.RoleId, r => r.Id, (ur, r) => r.Name!).ToListAsync(ct);

    /// <summary>
    /// Takes the user's Admin membership away (it means system Admin just as the grant does), or returns the refusal when
    /// they are a system Admin and no other active one would remain. The caller saves.
    /// </summary>
    private async Task<string?> RemoveAdminMembershipAsync(string userId, CancellationToken ct)
    {
        var adminRoles = _context.Set<IdentityRole>()
            .Where(r => r.NormalizedName == UserProfileRules.AdminRole.ToUpperInvariant()).Select(r => r.Id);
        var memberships = _context.Set<IdentityUserRole<string>>().Where(ur => adminRoles.Contains(ur.RoleId));
        var granted = _context.Set<SiteGrantDTO>()
            .Where(g => g.Scope == SiteGrantScope.System && g.RoleName == UserProfileRules.AdminRole).Select(g => g.UserId);
        var admins = _context.Set<IdentityUser>().AsNoTracking()
            .Where(u => granted.Contains(u.Id) || memberships.Any(ur => ur.UserId == u.Id));
        if (!await admins.AnyAsync(u => u.Id == userId, ct))
            return null;

        var now = DateTimeOffset.UtcNow;
        var deleted = _context.Set<UserProfileDTO>().Where(p => p.IsDeleted).Select(p => p.UserId);
        if (!await admins.AnyAsync(u => u.Id != userId && u.EmailConfirmed
                && (u.LockoutEnd == null || u.LockoutEnd <= now) && !deleted.Contains(u.Id), ct))
            return UserManagementGuards.LastAdminMessage;

        _context.Set<IdentityUserRole<string>>().RemoveRange(await memberships.Where(ur => ur.UserId == userId).ToListAsync(ct));
        return null;
    }

    private async Task<bool> LegacyAdminAsync(string userId, CancellationToken ct)
    {
        var admin = await _context.Set<IdentityRole>().AsNoTracking()
            .Where(r => r.NormalizedName == UserProfileRules.AdminRole.ToUpperInvariant())
            .Select(r => r.Id).FirstOrDefaultAsync(ct);
        return admin != null && await _context.Set<IdentityUserRole<string>>().AsNoTracking()
            .AnyAsync(ur => ur.UserId == userId && ur.RoleId == admin, ct);
    }
}
