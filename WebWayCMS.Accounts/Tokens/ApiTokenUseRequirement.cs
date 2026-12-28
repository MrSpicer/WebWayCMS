using Microsoft.AspNetCore.Authorization;

namespace WebWayCMS.Accounts.Tokens;

/// <summary>Needs a user who may use a token for something: any registered <see cref="ApiTokenUse"/>.</summary>
public sealed class ApiTokenUseRequirement : IAuthorizationRequirement
{
    /// <summary>The policy of the API tokens page.</summary>
    public const string PolicyName = "wwc.apitokens";
}
