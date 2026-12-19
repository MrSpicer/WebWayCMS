using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Data.Services.Users;
using WebWayCMS.Users;

namespace WebWayCMS.Core.Tests.Users;

[TestFixture]
public class UserManagementSettingsTests
{
    [Test]
    public void UserManagementOptions_DefaultsAndValidation()
    {
        Assert.Multiple(() =>
        {
            Assert.That(UserManagementOptions.SectionName, Is.EqualTo("UserManagement"));
            Assert.That(new UserManagementOptions().InvitationLifetimeDays, Is.EqualTo(7));
            Assert.That(new UserManagementOptions().IsValid(), Is.True);
            Assert.That(new UserManagementOptions { InvitationLifetimeDays = 0 }.IsValid(), Is.False);
            Assert.That(new UserManagementOptions { InvitationLifetimeDays = 90 }.IsValid(), Is.True);
            Assert.That(new UserManagementOptions { InvitationLifetimeDays = 91 }.IsValid(), Is.False);
            Assert.That(new UserManagementOptions { InvitationLifetimeDays = 20_000_000 }.IsValid(), Is.False);
            Assert.That(UserManagementOptions.ValidationMessage, Does.Contain("between 1 and 90"));
        });
    }

    [Test]
    public void InvitationTokenProvider_HasItsOwnProtectorAndSevenDayDefault()
    {
        var options = new InvitationTokenProviderOptions();
        var provider = new InvitationTokenProvider(
            new EphemeralDataProtectionProvider(),
            Options.Create(options),
            Substitute.For<ILogger<DataProtectorTokenProvider<IdentityUser>>>());

        Assert.Multiple(() =>
        {
            Assert.That(options.Name, Is.EqualTo("InvitationProtector"));
            Assert.That(options.TokenLifespan, Is.EqualTo(TimeSpan.FromDays(7)));
            Assert.That(provider.Name, Is.EqualTo("InvitationProtector"));
            Assert.That(InvitationTokenProvider.ProviderName, Is.EqualTo("Invitation"));
            Assert.That(InvitationTokenProvider.Purpose, Is.EqualTo("AcceptInvitation"));
        });
    }
}
