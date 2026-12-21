using Microsoft.Extensions.DependencyInjection;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Permissions;

namespace WebWayCMS.Kernel.Tests.Permissions;

/// <summary>How a module or host declares its permissions and default rules.</summary>
[TestFixture]
public class CmsPermissionBuilderExtensionsTests
{
    private static (IWebWayCmsBuilder Cms, ServiceCollection Services) Builder()
    {
        var services = new ServiceCollection();
        var cms = Substitute.For<IWebWayCmsBuilder>();
        cms.Services.Returns(services);
        return (cms, services);
    }

    [Test]
    public void AddPermission_RegistersANamedPermission()
    {
        var (cms, services) = Builder();

        Assert.That(cms.AddPermission("users.manage", "Manage users", "Accounts"), Is.SameAs(cms));

        using var provider = services.BuildServiceProvider();
        Assert.That(provider.GetServices<PermissionDefinition>().Single(),
            Is.EqualTo(new PermissionDefinition("users.manage", "Manage users", PermissionKind.Named, "Accounts")));
    }

    [Test]
    public void AddDefaultPermissionRule_RegistersTheRule()
    {
        var (cms, services) = Builder();
        var deny = new PermissionDefaultRule("Editor", ContentPermissions.Delete, PermissionEffect.Deny);

        Assert.That(cms.AddDefaultPermissionRule(deny), Is.SameAs(cms));
        cms.AddDefaultPermissionRule("Editor", "admin.use");

        using var provider = services.BuildServiceProvider();
        Assert.That(provider.GetServices<PermissionDefaultRule>(),
            Is.EqualTo(new[] { deny, new PermissionDefaultRule("Editor", "admin.use") }));
    }

    [Test]
    public void NullArguments_Throw()
    {
        var (cms, _) = Builder();
        Assert.Multiple(() =>
        {
            Assert.That(() => CmsPermissionBuilderExtensions.AddPermission(null!, "k", "n", "m"), Throws.ArgumentNullException);
            Assert.That(() => CmsPermissionBuilderExtensions.AddDefaultPermissionRule(null!, new PermissionDefaultRule("r", "p")), Throws.ArgumentNullException);
            Assert.That(() => cms.AddDefaultPermissionRule(null!), Throws.ArgumentNullException);
        });
    }
}
