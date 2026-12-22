using NUnit.Framework;

using WebWayCMS.Services.Permissions;

namespace WebWayCMS.Core.Tests.Permissions;

[TestFixture]
public class RequirePermissionAttributeTests
{
    [Test]
    public void NamesThePermissionsPolicy()
    {
        var attribute = new RequirePermissionAttribute("logs.view");

        Assert.Multiple(() =>
        {
            Assert.That(attribute.Permission, Is.EqualTo("logs.view"));
            Assert.That(attribute.Policy, Is.EqualTo("wwc.permission:logs.view"));
        });
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase(" ")]
    public void NoPermission_Throws(string? permission)
        => Assert.That(() => new RequirePermissionAttribute(permission!), Throws.InstanceOf<ArgumentException>());
}
