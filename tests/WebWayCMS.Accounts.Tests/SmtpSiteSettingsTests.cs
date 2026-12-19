using System.Net.Mail;

using Microsoft.Extensions.Options;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Data.Services.Settings;
using WebWayCMS.Identity;

namespace WebWayCMS.Identity.Tests;

[TestFixture]
public class SmtpSiteSettingsTests
{
    [Test]
    public async Task Send_UsesPerSiteSmtpSettings()
    {
        var dir = Path.Combine(Path.GetTempPath(), "WebWayCMS-SmtpSite-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var settings = Substitute.For<ISiteSettings>();
            settings.Get("Smtp:Host").Returns("[IP_ADDRESS]");
            settings.Get("Smtp:Port").Returns("2525");
            settings.Get("Smtp:EnableSsl").Returns("false");
            settings.Get("Smtp:UserName").Returns("user");
            settings.Get("Smtp:Password").Returns("pass");
            settings.Get("Smtp:FromAddress").Returns("site@example.test");
            settings.Get("Smtp:FromName").Returns("Site");
            var client = new SmtpClient
            {
                DeliveryMethod = SmtpDeliveryMethod.SpecifiedPickupDirectory,
                PickupDirectoryLocation = dir,
            };
            var sender = new SmtpEmailSender(
                Options.Create(new SmtpOptions { Host = "host", FromAddress = "site@example.test" }),
                () => client, settings);

            await sender.SendEmailAsync("site@example.test", "Subject", "<p>Body</p>");

            Assert.Multiple(() =>
            {
                Assert.That(client.Port, Is.EqualTo(2525));
                Assert.That(client.EnableSsl, Is.False);
                Assert.That(client.Credentials, Is.Not.Null);
                Assert.That(Directory.GetFiles(dir, "*.eml"), Has.Length.EqualTo(1));
            });
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Test]
    public void Send_MissingHostInSettings_FallsBackToOptions()
    {
        var settings = Substitute.For<ISiteSettings>();
        settings.Get("Smtp:Host").Returns((string?)null);
        settings.Get("Smtp:Port").Returns("not-int");
        settings.Get("Smtp:EnableSsl").Returns("not-bool");
        settings.Get("Smtp:UserName").Returns((string?)null);
        settings.Get("Smtp:Password").Returns((string?)null);
        settings.Get("Smtp:FromAddress").Returns((string?)null);
        settings.Get("Smtp:FromName").Returns((string?)null);
        var sender = new SmtpEmailSender(Options.Create(new SmtpOptions { FromAddress = "site@example.test" }), null, settings);

        Assert.That(async () => await sender.SendEmailAsync("site@example.test", "s", "b"), Throws.InvalidOperationException);
    }
}
