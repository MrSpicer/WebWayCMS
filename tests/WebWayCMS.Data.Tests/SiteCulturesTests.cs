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

    [TestCase("fr", "fr-ca")]
    [TestCase("fr-ca", "fr-fr")]
    [TestCase("zh-hans", "zh-hans-cn")]
    [TestCase("zh-hans", "zh-cn")]
    [TestCase("zh-hant", "zh-tw")]
    [TestCase("zh", "zh-hans")]
    [TestCase("qq", "qq-x1")]
    public void SameLanguage_SameLanguageWithoutConflictingScript_ReturnsTrue(string first, string second)
    {
        Assert.That(SiteCultures.SameLanguage(first, second), Is.True);
    }

    [TestCase("fr", "de")]
    [TestCase("zh-hans", "zh-hant")]
    [TestCase("zh-hans", "zh-tw")]
    [TestCase("zh-cn", "zh-hk")]
    [TestCase("sr-latn", "sr-cyrl-rs")]
    public void SameLanguage_OtherLanguageOrScript_ReturnsFalse(string first, string second)
    {
        Assert.That(SiteCultures.SameLanguage(first, second), Is.False);
    }

    [Test]
    public void SameLanguage_NullTag_Throws()
    {
        Assert.Multiple(() =>
        {
            Assert.That(() => SiteCultures.SameLanguage(null!, "fr"), Throws.ArgumentNullException);
            Assert.That(() => SiteCultures.SameLanguage("fr", null!), Throws.ArgumentNullException);
        });
    }
}
