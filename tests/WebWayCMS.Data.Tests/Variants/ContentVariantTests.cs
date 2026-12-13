using NUnit.Framework;

using WebWayCMS.Data.Services.Variants;

namespace WebWayCMS.Data.Tests.Variants;

[TestFixture]
public class ContentVariantTests
{
    [Test]
    public void Default_IsEmptyCultureAndSegment()
    {
        Assert.Multiple(() =>
        {
            Assert.That(ContentVariant.Default.Culture, Is.Empty);
            Assert.That(ContentVariant.Default.Segment, Is.Empty);
        });
    }

    [Test]
    public void Key_JoinsCultureAndSegment()
    {
        Assert.That(new ContentVariant("fr-ca", "seg").Key, Is.EqualTo("fr-ca:seg"));
    }

    [Test]
    public void DefaultStructValue_IsTheDefaultVariant_NotNulls()
    {
        var missing = default(ContentVariant);

        Assert.Multiple(() =>
        {
            Assert.That(missing.Culture, Is.Empty);
            Assert.That(missing.Segment, Is.Empty);
            Assert.That(missing.Key, Is.EqualTo(":"));
            Assert.That(missing, Is.EqualTo(ContentVariant.Default));
            Assert.That(missing.GetHashCode(), Is.EqualTo(ContentVariant.Default.GetHashCode()));
        });
    }
}
