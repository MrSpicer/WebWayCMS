using System.Security.Claims;

using Microsoft.AspNetCore.Identity;

namespace WebWayCMS.Users;

/// <summary>The <see cref="IUserPrincipalSource"/> over ASP.NET Core Identity: the principal a sign-in would build.</summary>
public sealed class IdentityUserPrincipalSource : IUserPrincipalSource
{
    private readonly UserManager<IdentityUser> _users;
    private readonly IUserClaimsPrincipalFactory<IdentityUser> _principals;

    public IdentityUserPrincipalSource(UserManager<IdentityUser> users, IUserClaimsPrincipalFactory<IdentityUser> principals)
    {
        _users = users ?? throw new ArgumentNullException(nameof(users));
        _principals = principals ?? throw new ArgumentNullException(nameof(principals));
    }

    public async Task<ClaimsPrincipal?> FindAsync(Guid userId, CancellationToken ct = default)
    {
        var user = await _users.FindByIdAsync(userId.ToString());
        if (user == null || await _users.IsLockedOutAsync(user) || !await _users.IsEmailConfirmedAsync(user))
            return null;
        return await _principals.CreateAsync(user);
    }
}
