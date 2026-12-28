using System.Security.Claims;

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Accounts.Navigation;
using WebWayCMS.Accounts.Permissions;
using WebWayCMS.Accounts.Tokens;
using WebWayCMS.Data.Services.Permissions;

namespace WebWayCMS.Accounts.Tests.Tokens;

/// <summary>Who sees and opens the API tokens page: whoever may use a token for something.</summary>
[TestFixture]
public class ApiTokenUseTests
{
    private static readonly ClaimsPrincipal User = new(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "u1")], "Test"));
    private static readonly ApiTokenUse[] Uses = [new("mcp.use", "MCP"), new("api.use", "Content API")];

    private static IPermissionService Allowing(params string[] keys)
    {
        var permissions = Substitute.For<IPermissionService>();
        permissions.CheckAsync(Arg.Is<PermissionSubject>(s => s.UserId == "u1"), Arg.Any<PermissionRequest>(), Arg.Any<CancellationToken>())
            .Returns(c => new PermissionDecision(keys.Contains(c.Arg<PermissionRequest>().Permission), PermissionDecisionReason.Rule));
        return permissions;
    }

    private static async Task<bool> MayOpenAsync(IEnumerable<ApiTokenUse> uses, IPermissionService permissions)
    {
        var requirement = new ApiTokenUseRequirement();
        var context = new AuthorizationHandlerContext([requirement], User, null);
        await new ApiTokenUseAuthorizationHandler(uses, permissions).HandleAsync(context);
        return context.HasSucceeded;
    }

    [Test]
    public void Handler_NullArguments_Throw()
    {
        Assert.Multiple(() =>
        {
            Assert.That(() => new ApiTokenUseAuthorizationHandler(null!, Allowing()), Throws.ArgumentNullException);
            Assert.That(() => new ApiTokenUseAuthorizationHandler(Uses, null!), Throws.ArgumentNullException);
        });
    }

    [Test]
    public async Task Page_OpensForAnyRegisteredUse_AndForNoOther()
    {
        var second = await MayOpenAsync(Uses, Allowing("api.use"));
        var other = await MayOpenAsync(Uses, Allowing("logs.view"));
        var noUses = await MayOpenAsync([], Allowing("api.use"));

        Assert.That((second, other, noUses), Is.EqualTo((true, false, false)));
    }

    [Test]
    public async Task NavLink_ShowsByItsPermissionAndAnyOfItsPermissions()
    {
        var open = await new AccountNavLink("P", "T").IsShownToAsync(User, null);
        var needsOne = await new AccountNavLink("P", "T", "a").IsShownToAsync(User, Allowing("a"));
        var lacksOne = await new AccountNavLink("P", "T", "a").IsShownToAsync(User, Allowing("b"));
        var anyOf = await new AccountNavLink("P", "T") { AnyPermission = ["a", "b"] }.IsShownToAsync(User, Allowing("b"));
        var noneOf = await new AccountNavLink("P", "T") { AnyPermission = [] }.IsShownToAsync(User, Allowing("b"));
        var noService = await new AccountNavLink("P", "T", "a").IsShownToAsync(User, null);

        Assert.That((open, needsOne, lacksOne, anyOf, noneOf, noService), Is.EqualTo((true, true, false, true, false, false)));
    }

    [Test]
    public async Task AllowsAnyAsync_NullKeys_Throws()
        => await Assert.ThatAsync(async () => await Allowing().AllowsAnyAsync(User, null!), Throws.ArgumentNullException);

    [Test]
    public void Use_CarriesItsSetup()
    {
        var use = Uses[0] with { Setup = (_, token) => new ApiTokenSetup("Text", token, "Copy it") };

        Assert.Multiple(() =>
        {
            Assert.That(use.DisplayName, Is.EqualTo("MCP"));
            Assert.That(use.Setup!(new DefaultHttpContext(), "wwc_x"), Is.EqualTo(new ApiTokenSetup("Text", "wwc_x", "Copy it")));
        });
    }
}
