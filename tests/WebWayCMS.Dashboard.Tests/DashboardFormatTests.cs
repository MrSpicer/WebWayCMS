using NUnit.Framework;

using WebWayCMS.Models.Dashboard;

namespace WebWayCMS.Core.Tests;

[TestFixture]
public class DashboardFormatTests
{
    [TestCase(0L, "0 B")]
    [TestCase(1023L, "1023 B")]
    [TestCase(1024L, "1 KB")]
    [TestCase(1536L, "1.5 KB")]
    [TestCase(20L * 1024 * 1024, "20 MB")]
    [TestCase(3L * 1024 * 1024 * 1024, "3 GB")]
    [TestCase(5000L * 1024 * 1024 * 1024 * 1024, "5000 TB")]
    public void Bytes_FormatsWithBinaryUnits(long bytes, string expected)
        => Assert.That(DashboardFormat.Bytes(bytes), Is.EqualTo(expected));
}
