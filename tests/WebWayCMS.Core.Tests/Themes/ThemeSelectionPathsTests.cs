using Microsoft.AspNetCore.Http;

using NUnit.Framework;

using WebWayCMS.Services.Themes;

namespace WebWayCMS.Core.Tests.Themes;

[TestFixture]
public class ThemeSelectionPathsTests
{
    [TestCase(null, false)]
    [TestCase("", false)]
    [TestCase("/wadmin", true)]
    [TestCase("/WADMIN/pages", true)]
    [TestCase("/wadmin-news", false)]
    [TestCase("/api", true)]
    [TestCase("/API/contentzones", true)]
    [TestCase("/apix", false)]
    [TestCase("/Identity", false)]
    [TestCase("/", false)]
    public void IsAdminSide_MatchesOnlyTheAdminSides(string? path, bool expected)
    {
        Assert.That(ThemeSelectionPaths.IsAdminSide(path), Is.EqualTo(expected));
    }
}
