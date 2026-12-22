using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Options;

namespace WebWayCMS.Services.Permissions;

/// <summary>Builds the policy of a <see cref="RequirePermissionAttribute"/> name; every other name is the default provider's.</summary>
public sealed class PermissionPolicyProvider : DefaultAuthorizationPolicyProvider
{
    public PermissionPolicyProvider(IOptions<AuthorizationOptions> options)
        : base(options)
    {
    }

    public override async Task<AuthorizationPolicy?> GetPolicyAsync(string policyName)
    {
        ArgumentNullException.ThrowIfNull(policyName);
        return policyName.StartsWith(RequirePermissionAttribute.PolicyPrefix, StringComparison.Ordinal)
            ? For(policyName[RequirePermissionAttribute.PolicyPrefix.Length..])
            : await base.GetPolicyAsync(policyName);
    }

    /// <summary>The policy that needs a signed-in user holding <paramref name="permission"/>.</summary>
    public static AuthorizationPolicy For(string permission, params string[] authenticationSchemes)
        => new AuthorizationPolicyBuilder(authenticationSchemes)
            .RequireAuthenticatedUser()
            .AddRequirements(new PermissionRequirement(permission))
            .Build();
}
