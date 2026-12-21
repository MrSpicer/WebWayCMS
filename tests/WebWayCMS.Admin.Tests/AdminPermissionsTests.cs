using Microsoft.Extensions.DependencyInjection;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Admin;
using WebWayCMS.Data.Services.Permissions;

namespace WebWayCMS.Admin.Tests;

/// <summary>The named permissions the Admin module declares.</summary>
[TestFixture]
public class AdminPermissionsTests
{
    [Test]
    public void Declare_AddsTheModulesPermissions()
    {
        var services = new ServiceCollection();
        var cms = Substitute.For<IWebWayCmsBuilder>();
        cms.Services.Returns(services);

        AdminPermissions.Declare(cms);

        using var provider = services.BuildServiceProvider();
        Assert.Multiple(() =>
        {
            Assert.That(provider.GetServices<PermissionDefinition>().Select(p => p.Key), Is.EqualTo(new[] { AdminPermissions.Use }));
            Assert.That(provider.GetServices<PermissionDefinition>().All(p => p.Kind == PermissionKind.Named && p.Module == "Admin"));
            Assert.That(provider.GetServices<PermissionDefaultRule>(), Is.EqualTo(new PermissionDefaultRule[] { new("Editor", AdminPermissions.Use) }));
        });
    }
}
