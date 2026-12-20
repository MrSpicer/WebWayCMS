using System.Security.Claims;

using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;

namespace WebWayCMS.Users;

/// <summary>
/// The <see cref="IUserPrincipalSource"/> over ASP.NET Core Identity: the principal a sign-in would build, with the roles
/// the user's grants give them on the current site (the <see cref="IClaimsTransformation"/> a request would run).
/// </summary>
public sealed class IdentityUserPrincipalSource : IUserPrincipalSource
{
    private readonly UserManager<IdentityUser> _users;
    private readonly IUserClaimsPrincipalFactory<IdentityUser> _principals;
    private readonly IClaimsTransformation? _claims;

    public IdentityUserPrincipalSource(
        UserManager<IdentityUser> users,
        IUserClaimsPrincipalFactory<IdentityUser> principals,
        IClaimsTransformation? claims = null)
    {
        _users = users ?? throw new ArgumentNullException(nameof(users));
        _principals = principals ?? throw new ArgumentNullException(nameof(principals));
        _claims = claims;
    }

    public async Task<ClaimsPrincipal?> FindAsync(Guid userId, CancellationToken ct = default)
    {
        var user = await _users.FindByIdAsync(userId.ToString());
        if (user == null || await _users.IsLockedOutAsync(user) || !await _users.IsEmailConfirmedAsync(user))
            return null;
        var principal = await _principals.CreateAsync(user);
        return _claims == null ? principal : await _claims.TransformAsync(principal);
    }
}
