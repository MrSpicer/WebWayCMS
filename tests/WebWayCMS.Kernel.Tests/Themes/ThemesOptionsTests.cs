using NUnit.Framework;

using WebWayCMS;

namespace WebWayCMS.Kernel.Tests.Themes;

[TestFixture]
public class ThemesOptionsTests
{
    [TestCase(null, false, false)]
    [TestCase("", false, false)]
    [TestCase("  ", false, false)]
    [TestCase("All", true, true)]
    [TestCase("All", false, true)]
    [TestCase("Admin", true, true)]
    [TestCase("Admin", false, false)]
    [TestCase("Public", false, true)]
    [TestCase("Public", true, false)]
    [TestCase("unknown", false, false)]
    public void Ignores_MatchesTheConfiguredSide(string? ignore, bool admin, bool expected)
    {
        Assert.That(new ThemesOptions { Ignore = ignore }.Ignores(admin), Is.EqualTo(expected));
    }
}
