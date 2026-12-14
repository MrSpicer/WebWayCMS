using NUnit.Framework;

using WebWayCMS.Data.Services.Sites;

namespace WebWayCMS.Data.Tests;

[TestFixture]
public class SiteCulturesTests
{
    [TestCase("en-us", "en-us")]
    [TestCase("  FR-ca  ", "fr-ca")]
    [TestCase("zh-hant-tw", "zh-hant-tw")]
    public void Normalize_ValidTag_IsTrimmedAndLowercased(string input, string expected)
        => Assert.That(SiteCultures.Normalize(input), Is.EqualTo(expected));

    [TestCase(null)]
    [TestCase("")]
    [TestCase("   ")]
    [TestCase("english language")]
    [TestCase("e")]
    [TestCase("en_us")]
    [TestCase("-fr")]
    public void Normalize_InvalidTag_IsNull(string? input)
        => Assert.That(SiteCultures.Normalize(input), Is.Null);

    [Test]
    public void Normalize_TooLong_IsNull()
    {
        var tag = "en-" + new string('a', 40);
        Assert.That(SiteCultures.Normalize(tag), Is.Null);
    }

    private static readonly SiteCultureInfo[] Cultures =
    [
        new("en-us", true, 0),
        new("fr-ca", false, 1),
    ];

    [Test]
    public void ResolveVariantCulture_Empty_IsTheDefaultCulture()
    {
        Assert.That(SiteCultures.ResolveVariantCulture(string.Empty, Cultures), Is.EqualTo(SiteCultures.DefaultCulture));
    }

    [Test]
    public void ResolveVariantCulture_UnknownCultures_AcceptsTheTag()
    {
        Assert.That(SiteCultures.ResolveVariantCulture("fr-ca", null), Is.EqualTo("fr-ca"));
    }

    [Test]
    public void ResolveVariantCulture_DefaultCultureTag_MapsToTheBareVariant()
    {
        Assert.That(SiteCultures.ResolveVariantCulture("en-us", Cultures), Is.EqualTo(SiteCultures.DefaultCulture));
    }

    [Test]
    public void ResolveVariantCulture_EnabledNonDefaultCulture_KeepsTheTag()
    {
        Assert.That(SiteCultures.ResolveVariantCulture("fr-ca", Cultures), Is.EqualTo("fr-ca"));
    }

    [Test]
    public void ResolveVariantCulture_NotEnabled_ReturnsNull()
    {
        Assert.Multiple(() =>
        {
            Assert.That(SiteCultures.ResolveVariantCulture("de", Cultures), Is.Null);
            Assert.That(SiteCultures.ResolveVariantCulture("fr-ca", []), Is.Null);
        });
    }
}
