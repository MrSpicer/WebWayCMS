using System.Security.Claims;

using Microsoft.AspNetCore.Authorization;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Data.Services.Permissions;
using WebWayCMS.Services.Permissions;

namespace WebWayCMS.Core.Tests.Permissions;

[TestFixture]
public class PermissionAuthorizationHandlerTests
{
    private static async Task<bool> SucceedsAsync(IPermissionService permissions, string permission)
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "u1"), new Claim(ClaimTypes.Role, "Editor")], "Test"));
        var context = new AuthorizationHandlerContext([new PermissionRequirement(permission)], user, null);
        await new PermissionAuthorizationHandler(permissions).HandleAsync(context);
        return context.HasSucceeded;
    }

    [Test]
    public async Task MeetsTheRequirement_OnlyWhenTheRulesAllowIt()
    {
        var permissions = Substitute.For<IPermissionService>();
        permissions.CheckAsync(
                Arg.Is<PermissionSubject>(s => s.UserId == "u1" && s.Roles.Contains("Editor")),
                Arg.Is<PermissionRequest>(r => r.Permission == "admin.use" && r.NodeId == null),
                Arg.Any<CancellationToken>())
            .Returns(new PermissionDecision(true, PermissionDecisionReason.Rule));
        permissions.CheckAsync(Arg.Any<PermissionSubject>(), Arg.Is<PermissionRequest>(r => r.Permission == "users.manage"), Arg.Any<CancellationToken>())
            .Returns(new PermissionDecision(false, PermissionDecisionReason.NoRule));

        Assert.Multiple(async () =>
        {
            Assert.That(await SucceedsAsync(permissions, "admin.use"), Is.True);
            Assert.That(await SucceedsAsync(permissions, "users.manage"), Is.False);
        });
    }

    [Test]
    public void NullService_Throws()
        => Assert.That(() => new PermissionAuthorizationHandler(null!), Throws.ArgumentNullException);
}
