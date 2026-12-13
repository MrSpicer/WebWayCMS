using NUnit.Framework;

using WebWayCMS.Data.Services.Variants;

namespace WebWayCMS.Data.Tests.Variants;

[TestFixture]
public class ContentVariantChainTests
{
    [Test]
    public void Default_IsASingleEntryChain()
    {
        var chain = ContentVariantChain.Default;

        Assert.Multiple(() =>
        {
            Assert.That(chain.IsSingleEntry, Is.True);
            Assert.That(chain.Entries, Is.EqualTo(new[] { ContentVariant.Default }));
            Assert.That(chain.Key, Is.EqualTo(":"));
        });
    }

    [Test]
    public void Constructor_DeduplicatesAndAppendsDefaultLast()
    {
        var fr = new ContentVariant("fr", string.Empty);

        var chain = new ContentVariantChain([ContentVariant.Default, fr, fr]);

        Assert.Multiple(() =>
        {
            Assert.That(chain.Entries, Is.EqualTo(new[] { fr, ContentVariant.Default }));
            Assert.That(chain.IsSingleEntry, Is.False);
            Assert.That(chain.Key, Is.EqualTo("fr:;:"));
        });
    }

    [Test]
    public void Constructor_Empty_IsDefaultOnly()
    {
        Assert.That(new ContentVariantChain([]).Entries, Is.EqualTo(new[] { ContentVariant.Default }));
    }

    [Test]
    public void Constructor_Null_Throws()
    {
        Assert.That(() => new ContentVariantChain(null!), Throws.ArgumentNullException);
    }
}
