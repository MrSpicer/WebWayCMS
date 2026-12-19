using NUnit.Framework;

namespace WebWayCMS.Host.Tests;

[TestFixture]
public class CmsDataProtectionOptionsTests
{
    [Test]
    public void Defaults_PersistToDatabaseUnderTheCmsName()
    {
        var options = new CmsDataProtectionOptions();

        Assert.Multiple(() =>
        {
            Assert.That(CmsDataProtectionOptions.SectionName, Is.EqualTo("DataProtection"));
            Assert.That(options.ApplicationName, Is.EqualTo(CmsDataProtectionOptions.DefaultApplicationName));
            Assert.That(options.PersistToDatabase, Is.True);
            Assert.That(options.IsValid(), Is.True);
        });
    }

    [TestCase(null, false)]
    [TestCase("", false)]
    [TestCase("   ", false)]
    [TestCase("my-site", true)]
    public void IsValid_ApplicationName_MustBeSet(string? name, bool expected)
    {
        var options = new CmsDataProtectionOptions { ApplicationName = name! };

        Assert.That(options.IsValid(), Is.EqualTo(expected));
    }
}
