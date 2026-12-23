using Microsoft.Extensions.DependencyInjection;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Data.Services.Permissions;

namespace WebWayCMS.Accounts.Tests.PersonalData;

[TestFixture]
public class AccountsPermissionsPersonalDataTests
{
    [Test]
    public void DeclarePersonalData_AddsExportAndPurge()
    {
        var services = new ServiceCollection();
        var cms = Substitute.For<IWebWayCmsBuilder>();
        cms.Services.Returns(services);

        AccountsPermissions.DeclarePersonalData(cms);

        using var provider = services.BuildServiceProvider();
        Assert.Multiple(() =>
        {
            Assert.That(provider.GetServices<PermissionDefinition>().Select(p => p.Key),
                Is.EqualTo(new[] { AccountsPermissions.ExportUserData, AccountsPermissions.PurgeUserData }));
            Assert.That(provider.GetServices<PermissionDefinition>().All(p => p.Kind == PermissionKind.Named && p.Module == "Accounts"));
        });
    }
}
