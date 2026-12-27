using System.Security.Claims;

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Accounts.Tokens;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.Permissions;

namespace WebWayCMS.Accounts.Tests.Tokens;

/// <summary>A caller without a token meets the site check only where the endpoint also takes a cookie.</summary>
[TestFixture]
public class ApiTokenSiteRequirementTests
{
    private static async Task<bool> MeetsAsync(bool allowWithoutToken, string? tokenId)
    {
        var claims = tokenId == null ? Array.Empty<Claim>() : [new Claim(PermissionSubject.TokenIdClaim, tokenId)];
        var http = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(claims, "Test")),
            // Refuses every token on every site.
            RequestServices = new ServiceCollection().AddSingleton(Substitute.For<IApiTokenService>()).BuildServiceProvider(),
        };
        var requirement = new ApiTokenSiteRequirement { AllowWithoutToken = allowWithoutToken };
        var context = new AuthorizationHandlerContext([requirement], http.User, http);
        await new ApiTokenSiteAuthorizationHandler().HandleAsync(context);
        return context.HasSucceeded;
    }

    [TestCase(true, null, true)]
    [TestCase(false, null, false)]
    [TestCase(true, "not-a-guid", false)]
    [TestCase(true, "11111111-1111-1111-1111-111111111111", false)]
    public async Task Handler_WithoutAToken_PassesOnlyWhenAllowed(bool allowWithoutToken, string? tokenId, bool expected)
        => Assert.That(await MeetsAsync(allowWithoutToken, tokenId), Is.EqualTo(expected));
}
