using NUnit.Framework;

namespace WebWayCMS.Host.Tests;

[TestFixture]
public class CmsHealthCheckOptionsTests
{
    [Test]
    public void Defaults_AreEnabledHealthzPaths()
    {
        var options = new CmsHealthCheckOptions();

        Assert.Multiple(() =>
        {
            Assert.That(CmsHealthCheckOptions.SectionName, Is.EqualTo("HealthChecks"));
            Assert.That(CmsHealthCheckOptions.ReadyTag, Is.EqualTo("ready"));
            Assert.That(options.Enabled, Is.True);
            Assert.That(options.LivePath, Is.EqualTo("/healthz/live"));
            Assert.That(options.ReadyPath, Is.EqualTo("/healthz/ready"));
            Assert.That(options.IsValid(), Is.True);
        });
    }

    [TestCase("/live", "/ready", true)]
    [TestCase("/a", "/a/b", true)]
    [TestCase(null, "/ready", false)]
    [TestCase("", "/ready", false)]
    [TestCase("/", "/ready", false)]
    [TestCase("live", "/ready", false)]
    [TestCase("//evil", "/ready", false)]
    [TestCase("/live?x=1", "/ready", false)]
    [TestCase("/live#x", "/ready", false)]
    [TestCase("/li\\ve", "/ready", false)]
    [TestCase("/li ve", "/ready", false)]
    [TestCase("/live", "/ready?", false)]
    [TestCase("/same", "/same", false)]
    [TestCase("/same", "/SAME/", false)]
    public void IsValid_Paths(string? live, string? ready, bool expected)
    {
        var options = new CmsHealthCheckOptions { LivePath = live!, ReadyPath = ready! };

        Assert.That(options.IsValid(), Is.EqualTo(expected));
    }

    [TestCase("/healthz/live", true)]
    [TestCase("/healthz/ready", true)]
    [TestCase("/HEALTHZ/READY", true)]
    [TestCase("/healthz/ready/", true)]
    [TestCase("/healthz/ready/x", true)]
    [TestCase("/healthz/readyx", false)]
    [TestCase("/healthz", false)]
    [TestCase("/", false)]
    [TestCase("", false)]
    [TestCase(null, false)]
    public void IsHealthPath_SegmentBoundaryMatch(string? path, bool expected)
    {
        Assert.That(new CmsHealthCheckOptions().IsHealthPath(path), Is.EqualTo(expected));
    }

    [Test]
    public void IsHealthPath_ConfiguredPathWithTrailingSlash_StillMatches()
    {
        var options = new CmsHealthCheckOptions { LivePath = "/up/", ReadyPath = "/ready" };

        Assert.Multiple(() =>
        {
            Assert.That(options.IsHealthPath("/up"), Is.True);
            Assert.That(options.IsHealthPath("/upx"), Is.False);
        });
    }
}
