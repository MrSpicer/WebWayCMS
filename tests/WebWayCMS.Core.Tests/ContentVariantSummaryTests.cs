using NUnit.Framework;

using WebWayCMS.Models.Shared;

namespace WebWayCMS.Core.Tests;

[TestFixture]
public class ContentVariantSummaryTests
{
    [Test]
    public void IsDefault_TrueOnlyForTheEmptyCultureAndSegment()
    {
        Assert.Multiple(() =>
        {
            Assert.That(new ContentVariantSummary(string.Empty, string.Empty, false, false, null).IsDefault, Is.True);
            Assert.That(new ContentVariantSummary("fr-ca", string.Empty, false, false, null).IsDefault, Is.False);
            Assert.That(new ContentVariantSummary(string.Empty, "seg", false, false, null).IsDefault, Is.False);
        });
    }
}
