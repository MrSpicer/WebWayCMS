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
}
