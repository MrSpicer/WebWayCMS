using NUnit.Framework;

using WebWayCMS.Data.Services.Sites;

namespace WebWayCMS.Data.Tests;

[TestFixture]
public class CmsReservedPathsTests
{
    [TestCase(null)]
    [TestCase("")]
    [TestCase("/")]
    [TestCase("/about")]
    [TestCase("/wadminx")]
    [TestCase("/_previewx")]
    [TestCase("/Identity2")]
    [TestCase("/apix")]
    [TestCase("/mcpfoo")]
    public void IsReserved_OrdinaryPath_IsFalse(string? path)
        => Assert.That(CmsReservedPaths.IsReserved(path), Is.False);

    [TestCase("/wadmin")]
    [TestCase("/wadmin/users")]
    [TestCase("/WADMIN/Pages")]
    [TestCase("/_preview")]
    [TestCase("/_preview/00000000-0000-0000-0000-000000000001")]
    [TestCase("/Identity")]
    [TestCase("/identity/account/login")]
    [TestCase("/api")]
    [TestCase("/api/contentzones/items")]
    [TestCase("/mcp")]
    [TestCase("/MCP/tools")]
    public void IsReserved_ReservedPathOrBelow_IsTrue(string path)
        => Assert.That(CmsReservedPaths.IsReserved(path), Is.True);
}
