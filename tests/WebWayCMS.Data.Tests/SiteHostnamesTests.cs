using NUnit.Framework;

using WebWayCMS.Data.Services.Sites;

namespace WebWayCMS.Data.Tests;

[TestFixture]
public class SiteHostnamesTests
{
    [TestCase("www.Example.COM", "www.example.com")]
    [TestCase("  localhost  ", "localhost")]
    [TestCase("localhost:8080", "localhost:8080")]
    public void Normalize_ValidHostname_IsTrimmedAndLowercase(string raw, string expected)
        => Assert.That(SiteHostnames.Normalize(raw), Is.EqualTo(expected));

    [TestCase(null)]
    [TestCase("")]
    [TestCase("   ")]
    [TestCase("https://example.com")]
    [TestCase("example.com/path")]
    [TestCase("ex ample.com")]
    [TestCase("a\\b")]
    [TestCase("user@example.com")]
    [TestCase("example.com?x")]
    [TestCase("example.com#x")]
    public void Normalize_InvalidHostname_IsNull(string? raw)
        => Assert.That(SiteHostnames.Normalize(raw), Is.Null);

    [Test]
    public void Normalize_TooLong_IsNull()
        => Assert.That(SiteHostnames.Normalize(new string('a', 254)), Is.Null);
}
