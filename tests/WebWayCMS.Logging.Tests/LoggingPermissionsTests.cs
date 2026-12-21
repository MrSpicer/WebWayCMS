using Microsoft.Extensions.DependencyInjection;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Logging;
using WebWayCMS.Data.Services.Permissions;

namespace WebWayCMS.Logging.Tests;

/// <summary>The named permissions the Logging module declares.</summary>
[TestFixture]
public class LoggingPermissionsTests
{
    [Test]
    public void Declare_AddsTheModulesPermissions()
    {
        var services = new ServiceCollection();
        var cms = Substitute.For<IWebWayCmsBuilder>();
        cms.Services.Returns(services);

        LoggingPermissions.Declare(cms);

        using var provider = services.BuildServiceProvider();
        Assert.Multiple(() =>
        {
            Assert.That(provider.GetServices<PermissionDefinition>().Select(p => p.Key), Is.EqualTo(new[] { LoggingPermissions.View }));
            Assert.That(provider.GetServices<PermissionDefinition>().All(p => p.Kind == PermissionKind.Named && p.Module == "Logging"));
            Assert.That(provider.GetServices<PermissionDefaultRule>(), Is.EqualTo(new PermissionDefaultRule[] {  }));
        });
    }
}
