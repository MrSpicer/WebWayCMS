using NUnit.Framework;

using WebWayCMS.Data.Services.Themes;

namespace WebWayCMS.Data.Tests.Themes;

[TestFixture]
public class ThemeCatalogTests
{
    private static InstalledTheme Theme(string name)
        => new(new ThemeManifest { Name = name, Supports = ["public"] }, "Assembly");

    [Test]
    public void Constructor_Null_Throws()
    {
        Assert.That(() => new ThemeCatalog(null!), Throws.ArgumentNullException);
    }

    [Test]
    public void Find_MatchesByNameCaseInsensitively_AndNullWhenAbsent()
    {
        var catalog = new ThemeCatalog([Theme("Acme")]);

        Assert.Multiple(() =>
        {
            Assert.That(catalog.Themes, Has.Count.EqualTo(1));
            Assert.That(catalog.Find("acme")?.Name, Is.EqualTo("Acme"));
            Assert.That(catalog.Find(null), Is.Null);
            Assert.That(catalog.Find(""), Is.Null);
            Assert.That(catalog.Find("   "), Is.Null);
            Assert.That(catalog.Find("Other"), Is.Null);
        });
    }
}
