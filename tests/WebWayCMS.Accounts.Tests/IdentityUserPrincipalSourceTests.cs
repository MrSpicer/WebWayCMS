using Microsoft.AspNetCore.Identity;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Core.Tests.Users;
using WebWayCMS.Users;

namespace WebWayCMS.Accounts.Tests;

[TestFixture]
public class IdentityUserPrincipalSourceTests
{
    [Test]
    public void Constructor_NullDependency_Throws()
    {
        var users = IdentityTestDoubles.UserManager();
        Assert.Multiple(() =>
        {
            Assert.That(() => new IdentityUserPrincipalSource(null!, Substitute.For<IUserClaimsPrincipalFactory<IdentityUser>>()), Throws.ArgumentNullException);
            Assert.That(() => new IdentityUserPrincipalSource(users, null!), Throws.ArgumentNullException);
        });
    }

    [TestCase(false, true, true)]
    [TestCase(true, true, false)]
    [TestCase(false, false, false)]
    public async Task FindAsync_OnlyAUserWhoCouldSignIn(bool lockedOut, bool confirmed, bool found)
    {
        var id = Guid.NewGuid();
        var user = new IdentityUser();
        var users = IdentityTestDoubles.UserManager();
        users.FindByIdAsync(id.ToString()).Returns(user);
        users.IsLockedOutAsync(user).Returns(lockedOut);
        users.IsEmailConfirmedAsync(user).Returns(confirmed);
        var principals = Substitute.For<IUserClaimsPrincipalFactory<IdentityUser>>();
        principals.CreateAsync(user).Returns(new System.Security.Claims.ClaimsPrincipal());

        Assert.That(await new IdentityUserPrincipalSource(users, principals).FindAsync(id) != null, Is.EqualTo(found));
    }

    [Test]
    public async Task FindAsync_GivesTheRolesOfTheCurrentSite()
    {
        var id = Guid.NewGuid();
        var user = new IdentityUser();
        var users = IdentityTestDoubles.UserManager();
        users.FindByIdAsync(id.ToString()).Returns(user);
        users.IsEmailConfirmedAsync(user).Returns(true);
        var signedIn = new System.Security.Claims.ClaimsPrincipal();
        var onThisSite = new System.Security.Claims.ClaimsPrincipal();
        var principals = Substitute.For<IUserClaimsPrincipalFactory<IdentityUser>>();
        principals.CreateAsync(user).Returns(signedIn);
        var claims = Substitute.For<Microsoft.AspNetCore.Authentication.IClaimsTransformation>();
        claims.TransformAsync(signedIn).Returns(onThisSite);

        Assert.That(await new IdentityUserPrincipalSource(users, principals, claims).FindAsync(id), Is.SameAs(onThisSite));
    }
}
