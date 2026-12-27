using Microsoft.AspNetCore.Authorization;

using WebWayCMS.Accounts.Permissions;
using WebWayCMS.Data.Services.Permissions;

namespace WebWayCMS.Accounts.Tokens;

/// <summary>Meets an <see cref="ApiTokenUseRequirement"/> for a user holding the permission of any registered use.</summary>
public sealed class ApiTokenUseAuthorizationHandler : AuthorizationHandler<ApiTokenUseRequirement>
{
    private readonly IEnumerable<ApiTokenUse> _uses;
    private readonly IPermissionService _permissions;

    public ApiTokenUseAuthorizationHandler(IEnumerable<ApiTokenUse> uses, IPermissionService permissions)
    {
        _uses = uses ?? throw new ArgumentNullException(nameof(uses));
        _permissions = permissions ?? throw new ArgumentNullException(nameof(permissions));
    }

    protected override async Task HandleRequirementAsync(AuthorizationHandlerContext context, ApiTokenUseRequirement requirement)
    {
        if (await _permissions.AllowsAnyAsync(context.User, _uses.Select(u => u.Permission)))
            context.Succeed(requirement);
    }
}
