using Microsoft.Extensions.DependencyInjection;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Mcp;
using WebWayCMS.Data.Services.Permissions;

namespace WebWayCMS.Mcp.Tests;

/// <summary>The named permissions the Mcp module declares.</summary>
[TestFixture]
public class McpPermissionsTests
{
    [Test]
    public void Declare_AddsTheModulesPermissions()
    {
        var services = new ServiceCollection();
        var cms = Substitute.For<IWebWayCmsBuilder>();
        cms.Services.Returns(services);

        McpPermissions.Declare(cms);

        using var provider = services.BuildServiceProvider();
        Assert.Multiple(() =>
        {
            Assert.That(provider.GetServices<PermissionDefinition>().Select(p => p.Key), Is.EqualTo(new[] { McpPermissions.Use }));
            Assert.That(provider.GetServices<PermissionDefinition>().All(p => p.Kind == PermissionKind.Named && p.Module == "Mcp"));
            Assert.That(provider.GetServices<PermissionDefaultRule>(), Is.EqualTo(new PermissionDefaultRule[] {  }));
        });
    }
}
