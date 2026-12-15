using NUnit.Framework;

using WebWayCMS.Data.Services.Variants;

namespace WebWayCMS.Data.Tests.Variants;

[TestFixture]
public class ContentSegmentsTests
{
    [TestCase(null, "")]
    [TestCase("", "")]
    [TestCase("   ", "")]
    [TestCase(" seg ", "seg")]
    [TestCase("xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx", "xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx")]
    public void Normalize_TrimsBlankAndValidLengths(string? input, string expected)
        => Assert.That(ContentSegments.Normalize(input), Is.EqualTo(expected));

    [Test]
    public void Normalize_Overlong_IsNull()
        => Assert.That(ContentSegments.Normalize(new string('x', 65)), Is.Null);
}
