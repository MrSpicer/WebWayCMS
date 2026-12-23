using NUnit.Framework;

using WebWayCMS.Data.Services.Themes;

namespace WebWayCMS.Data.Tests.Themes;

[TestFixture]
public class InstalledThemeTests
{
    [Test]
    public void Properties_UseTitleFallbackAndSupports()
    {
        var noTitle = new InstalledTheme(new ThemeManifest { Name = "Acme", Supports = ["public"] }, "Acme.Assembly");
        var titled = new InstalledTheme(new ThemeManifest { Name = "Acme", Title = "Acme Title", Supports = ["admin"] }, "Acme.Assembly");

        Assert.Multiple(() =>
        {
            Assert.That(noTitle.Name, Is.EqualTo("Acme"));
            Assert.That(noTitle.Title, Is.EqualTo("Acme"));
            Assert.That(noTitle.SupportsPublic, Is.True);
            Assert.That(noTitle.SupportsAdmin, Is.False);
            Assert.That(noTitle.AssemblyName, Is.EqualTo("Acme.Assembly"));
            Assert.That(titled.Title, Is.EqualTo("Acme Title"));
            Assert.That(titled.SupportsPublic, Is.False);
            Assert.That(titled.SupportsAdmin, Is.True);
        });
    }
}
