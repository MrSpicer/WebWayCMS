using Microsoft.Extensions.DependencyInjection;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Accounts;
using WebWayCMS.Data.Services.Permissions;

namespace WebWayCMS.Accounts.Tests;

/// <summary>The named permissions the Accounts module declares.</summary>
[TestFixture]
public class AccountsPermissionsTests
{
    [Test]
    public void Declare_AddsTheModulesPermissions()
    {
        var services = new ServiceCollection();
        var cms = Substitute.For<IWebWayCmsBuilder>();
        cms.Services.Returns(services);

        AccountsPermissions.Declare(cms);

        using var provider = services.BuildServiceProvider();
        Assert.Multiple(() =>
        {
            Assert.That(provider.GetServices<PermissionDefinition>().Select(p => p.Key), Is.EqualTo(new[] { AccountsPermissions.ManageUsers, AccountsPermissions.ManageRoles }));
            Assert.That(provider.GetServices<PermissionDefinition>().All(p => p.Kind == PermissionKind.Named && p.Module == "Accounts"));
            Assert.That(provider.GetServices<PermissionDefaultRule>(), Is.EqualTo(new PermissionDefaultRule[] {  }));
        });
    }
}
