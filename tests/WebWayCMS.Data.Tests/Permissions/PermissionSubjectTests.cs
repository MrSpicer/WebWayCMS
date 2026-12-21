using System.Security.Claims;

using NUnit.Framework;

using WebWayCMS.Data.Services.Permissions;

namespace WebWayCMS.Data.Tests.Permissions;

/// <summary>Who a principal is to the evaluator.</summary>
[TestFixture]
public class PermissionSubjectTests
{
    [Test]
    public void From_AVisitor_IsAnonymous()
    {
        Assert.Multiple(() =>
        {
            Assert.That(PermissionSubject.From(null), Is.SameAs(PermissionSubject.Anonymous));
            Assert.That(PermissionSubject.From(new ClaimsPrincipal(new ClaimsIdentity())), Is.SameAs(PermissionSubject.Anonymous));
            Assert.That(PermissionSubject.From(new ClaimsPrincipal()), Is.SameAs(PermissionSubject.Anonymous));
            Assert.That(PermissionSubject.Anonymous.IsSignedIn, Is.False);
        });
    }

    [Test]
    public void From_ASignedInUser_ReadsTheirRolesOfBothClaimTypes()
    {
        var cookie = new ClaimsIdentity(
            [new Claim(ClaimTypes.NameIdentifier, "u1"), new Claim(ClaimTypes.Role, "Editor"), new Claim(PermissionSubject.SystemAdminClaim, "true")],
            "Cookies");
        var token = new ClaimsIdentity([new Claim("role", "Authors"), new Claim(ClaimTypes.Role, "Writers")], "Bearer", "name", "role");

        var subject = PermissionSubject.From(new ClaimsPrincipal([cookie, token]));

        Assert.Multiple(() =>
        {
            Assert.That(subject.UserId, Is.EqualTo("u1"));
            Assert.That(subject.IsSignedIn, Is.True);
            Assert.That(subject.IsSystemAdmin, Is.True);
            Assert.That(subject.Roles, Is.EquivalentTo(new[] { "Editor", "Authors", "Writers" }));
            Assert.That(subject.Roles.Contains("editor"), Is.True);
        });
    }

    [Test]
    public void From_AUserWithoutTheAdminClaim_IsNotASystemAdmin()
    {
        var subject = PermissionSubject.From(new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Role, "Admin")], "Cookies")));

        Assert.Multiple(() =>
        {
            Assert.That(subject.IsSystemAdmin, Is.False);
            Assert.That(subject.UserId, Is.Null);
        });
    }
}
