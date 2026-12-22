using Microsoft.AspNetCore.Authorization;

using WebWayCMS.Data.Services.Permissions;

namespace WebWayCMS.Services.Permissions;

/// <summary>Meets a <see cref="PermissionRequirement"/> when the permission rules allow it to the user on the current site.</summary>
public sealed class PermissionAuthorizationHandler : AuthorizationHandler<PermissionRequirement>
{
    private readonly IPermissionService _permissions;

    public PermissionAuthorizationHandler(IPermissionService permissions)
    {
        _permissions = permissions ?? throw new ArgumentNullException(nameof(permissions));
    }

    protected override async Task HandleRequirementAsync(AuthorizationHandlerContext context, PermissionRequirement requirement)
    {
        var decision = await _permissions.CheckAsync(PermissionSubject.From(context.User), new PermissionRequest(requirement.Permission));
        if (decision.Allowed)
            context.Succeed(requirement);
    }
}
