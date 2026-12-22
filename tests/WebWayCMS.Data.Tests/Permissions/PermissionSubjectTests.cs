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

    [Test]
    public void From_ALimitedToken_ReadsItsPermissions()
    {
        var subject = PermissionSubject.From(new ClaimsPrincipal(new ClaimsIdentity(
            [
                new Claim(ClaimTypes.NameIdentifier, "u1"),
                new Claim(PermissionSubject.SystemAdminClaim, "true"),
                new Claim(PermissionSubject.TokenPermissionsClaim, " content.view  mcp.use "),
            ], "Bearer")));

        Assert.Multiple(() =>
        {
            Assert.That(subject.Limit, Is.EquivalentTo(new[] { "content.view", "mcp.use" }));
            Assert.That(subject.IsLimited, Is.True);
            Assert.That(subject.HasAllRights, Is.False, "a limited token of a system Admin is not unrestricted");
            Assert.That(subject.Permits("CONTENT.VIEW"), Is.True);
            Assert.That(subject.Permits(ContentPermissions.Edit), Is.False);
        });
    }

    [Test]
    public void Limit_None_OrHoldingAll_LeavesNothingOut()
    {
        var admin = new PermissionSubject("u1", new HashSet<string>(), true, true);
        var all = admin with { Limit = new HashSet<string> { ContentPermissions.All, "mcp.use" } };
        var member = new PermissionSubject("u2", new HashSet<string>(), true, false);

        Assert.Multiple(() =>
        {
            Assert.That(admin.Limit, Is.Null);
            Assert.That(admin.IsLimited, Is.False);
            Assert.That(admin.HasAllRights, Is.True);
            Assert.That(admin.Permits(ContentPermissions.Delete), Is.True);
            Assert.That(all.IsLimited, Is.False);
            Assert.That(all.HasAllRights, Is.True);
            Assert.That(all.Permits(ContentPermissions.Delete), Is.True);
            Assert.That(member.HasAllRights, Is.False);
        });
    }
}
