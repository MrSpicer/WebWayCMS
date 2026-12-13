using NUnit.Framework;

using WebWayCMS.Data.Services.Variants;

namespace WebWayCMS.Data.Tests.Variants;

[TestFixture]
public class DefaultContentVariantResolverTests
{
    [Test]
    public void Resolve_ReturnsTheDefaultChain()
    {
        Assert.That(new DefaultContentVariantResolver().Resolve().Entries, Is.EqualTo(new[] { ContentVariant.Default }));
    }

    [Test]
    public void IsCacheable_IsTrue()
    {
        Assert.That(new DefaultContentVariantResolver().IsCacheable, Is.True);
    }
}
