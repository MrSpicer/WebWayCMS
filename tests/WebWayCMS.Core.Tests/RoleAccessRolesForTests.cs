using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Controllers.Admin.Handlers;
using WebWayCMS.Data.Services.Lifecycle;

namespace WebWayCMS.Core.Tests;

/// <summary>The handler role rule a caller without the lifecycle gate applies.</summary>
[TestFixture]
public class RoleAccessRolesForTests
{
    [Test]
    public void RolesFor_PublishNeedsPublishRoles_HistoryNeedsAdmin_TheRestWriteRoles()
    {
        var handler = Substitute.For<IAdminCrudHandler>();
        handler.WriteRoles.Returns(["Editor"]);
        handler.PublishRoles.Returns(["Publisher"]);

        Assert.Multiple(() =>
        {
            Assert.That(RoleAccess.RolesFor(handler, ContentLifecycleAction.Publish), Is.EqualTo(new[] { "Publisher" }));
            Assert.That(RoleAccess.RolesFor(handler, ContentLifecycleAction.Unpublish), Is.EqualTo(new[] { "Publisher" }));
            Assert.That(RoleAccess.RolesFor(handler, ContentLifecycleAction.Save), Is.EqualTo(new[] { "Editor" }));
            Assert.That(RoleAccess.RolesFor(handler, ContentLifecycleAction.Revert), Is.Null);
            Assert.That(RoleAccess.RolesFor(handler, ContentLifecycleAction.Discard), Is.Null);
            Assert.That(() => RoleAccess.RolesFor(null!, ContentLifecycleAction.Save), Throws.ArgumentNullException);
        });
    }
}
