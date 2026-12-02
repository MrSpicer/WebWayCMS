using NUnit.Framework;

using WebWayCMS.Hosting;

namespace WebWayCMS.Core.Tests.Hosting;

[TestFixture]
public class PublicUrlOptionsTests
{
    [Test]
    public void SectionName_IsPublicUrl()
    {
        Assert.That(PublicUrlOptions.SectionName, Is.EqualTo("PublicUrl"));
    }

    [TestCase(null, true, true)]
    [TestCase("  ", true, true)]
    [TestCase(null, false, false)]
    [TestCase("", false, false)]
    [TestCase("https://www.example.com", false, true)]
    [TestCase("http://localhost:45847/", false, true)]
    [TestCase("https://example.com/cms", false, true)]
    [TestCase("ftp://example.com", false, false)]
    [TestCase("/relative", false, false)]
    [TestCase("not a url", true, false)]
    [TestCase("https://example.com/?a=1", false, false)]
    [TestCase("https://example.com/#top", false, false)]
    [TestCase("https://user:pass@example.com", false, false)]
    public void IsValid_ChecksTheUrlAndRequiresItOutsideDevelopment(string? baseUrl, bool isDevelopment, bool expected)
    {
        Assert.That(new PublicUrlOptions { BaseUrl = baseUrl }.IsValid(isDevelopment), Is.EqualTo(expected));
    }

    [TestCase(null, null)]
    [TestCase(" ", null)]
    [TestCase("ftp://example.com", null)]
    [TestCase("https://www.example.com", "https://www.example.com")]
    [TestCase(" https://Example.com:8443/cms/ ", "https://example.com:8443/cms")]
    public void NormalizedBaseUrl_TrimsTheTrailingSlash(string? baseUrl, string? expected)
    {
        Assert.That(new PublicUrlOptions { BaseUrl = baseUrl }.NormalizedBaseUrl(), Is.EqualTo(expected));
    }
}
