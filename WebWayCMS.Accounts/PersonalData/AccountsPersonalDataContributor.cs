using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;
using WebWayCMS.PersonalData;

namespace WebWayCMS.Accounts.PersonalData;

/// <summary>
/// The Accounts module's personal data contributor: Identity fields, roles and grants, external logins, passkeys (their
/// names and dates only), profile names, last login and invite/delete stamps. Never the password hash, authenticator key,
/// recovery codes, security stamp or passkey key material.
/// </summary>
public sealed class AccountsPersonalDataContributor : IPersonalDataContributor
{
    private readonly AccountsDbContext _context;
    private readonly UserManager<IdentityUser> _users;

    public AccountsPersonalDataContributor(AccountsDbContext context, UserManager<IdentityUser> users)
    {
        _context = context ?? throw new ArgumentNullException(nameof(context));
        _users = users ?? throw new ArgumentNullException(nameof(users));
    }

    public string SectionName => "Accounts";

    public PersonalDataStore Store => PersonalDataStore.Catalog;

    public async Task<object?> ExportAsync(string userId, CancellationToken ct = default)
    {
        var user = await _users.FindByIdAsync(userId);
        if (user == null)
            return null;

        var profile = await _context.Set<UserProfileDTO>().AsNoTracking()
            .FirstOrDefaultAsync(p => p.UserId == userId, ct);
        var membershipRoles = await (
                from ur in _context.Set<IdentityUserRole<string>>().AsNoTracking()
                where ur.UserId == userId
                join role in _context.Set<IdentityRole>().AsNoTracking() on ur.RoleId equals role.Id
                orderby role.Name
                select role.Name)
            .ToListAsync(ct);
        var grants = await _context.Set<SiteGrantDTO>().AsNoTracking()
            .Where(g => g.UserId == userId)
            .OrderBy(g => g.Scope).ThenBy(g => g.RoleName)
            .Select(g => new { g.RoleName, g.Scope, g.ScopeId })
            .ToListAsync(ct);
        var logins = (await _users.GetLoginsAsync(user))
            .Select(l => new { l.LoginProvider, l.ProviderDisplayName, l.ProviderKey })
            .ToList();
        var passkeyRows = (await _users.GetPasskeysAsync(user))
            .Select(p => new { p.Name, p.CreatedAt })
            .ToList();

        return new
        {
            Identity = new
            {
                user.UserName,
                user.Email,
                user.EmailConfirmed,
                user.PhoneNumber,
                user.PhoneNumberConfirmed,
                user.TwoFactorEnabled,
                user.LockoutEnd,
                user.AccessFailedCount,
            },
            Roles = membershipRoles,
            Grants = grants,
            ExternalLogins = logins,
            Passkeys = passkeyRows,
            Profile = profile == null
                ? null
                : new
                {
                    profile.DisplayName,
                    profile.FirstName,
                    profile.LastName,
                    profile.LastLoginUtc,
                    profile.InvitedUtc,
                    profile.DeletedUtc,
                },
        };
    }

    public async Task EraseAsync(string userId, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(userId))
            return;

        _context.Set<UserProfileDTO>().RemoveRange(
            await _context.Set<UserProfileDTO>().Where(p => p.UserId == userId).ToListAsync(ct));
        _context.Set<SiteGrantDTO>().RemoveRange(
            await _context.Set<SiteGrantDTO>().Where(g => g.UserId == userId).ToListAsync(ct));
        _context.Set<IdentityUserRole<string>>().RemoveRange(
            await _context.Set<IdentityUserRole<string>>().Where(r => r.UserId == userId).ToListAsync(ct));
        _context.Set<IdentityUserLogin<string>>().RemoveRange(
            await _context.Set<IdentityUserLogin<string>>().Where(l => l.UserId == userId).ToListAsync(ct));
        _context.Set<IdentityUserToken<string>>().RemoveRange(
            await _context.Set<IdentityUserToken<string>>().Where(t => t.UserId == userId).ToListAsync(ct));
        _context.Set<IdentityUserPasskey<string>>().RemoveRange(
            await _context.Set<IdentityUserPasskey<string>>().Where(p => p.UserId == userId).ToListAsync(ct));
        await _context.SaveChangesAsync(ct);
    }
}
