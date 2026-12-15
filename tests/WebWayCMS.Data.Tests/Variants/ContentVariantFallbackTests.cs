using NUnit.Framework;

using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Data.Services.Variants;

namespace WebWayCMS.Data.Tests.Variants;

[TestFixture]
public class ContentVariantFallbackTests
{
    private static readonly IReadOnlyList<SiteCultureInfo> Cultures =
    [
        new("en", true, 0),
        new("fr", false, 1),
        new("fr-ca", false, 2)
    ];

    [Test]
    public void ChainFor_DefaultVariant_IsTheDefaultChain()
        => Assert.That(ContentVariantFallback.ChainFor(ContentVariant.Default, Cultures).Entries,
            Is.EqualTo(new[] { ContentVariant.Default }));

    [Test]
    public void ChainFor_ChildCulture_GoesThroughItsParentToTheDefault()
        => Assert.That(ContentVariantFallback.ChainFor(new ContentVariant("fr-ca", string.Empty), Cultures).Entries,
            Is.EqualTo(new[] { new ContentVariant("fr-ca", string.Empty), new ContentVariant("fr", string.Empty), ContentVariant.Default }));

    [Test]
    public void ChainFor_CultureAndSegment_DropsTheSegmentFirst()
        => Assert.That(ContentVariantFallback.ChainFor(new ContentVariant("fr", "vip"), Cultures).Entries,
            Is.EqualTo(new[] { new ContentVariant("fr", "vip"), new ContentVariant("fr", string.Empty), ContentVariant.Default }));

    [Test]
    public void ChainFor_SegmentOfTheDefaultCulture_FallsBackToTheDefault()
        => Assert.That(ContentVariantFallback.ChainFor(new ContentVariant(string.Empty, "vip"), Cultures).Entries,
            Is.EqualTo(new[] { new ContentVariant(string.Empty, "vip"), ContentVariant.Default }));

    [Test]
    public void After_LeavesOutTheVariantItself()
        => Assert.That(ContentVariantFallback.After(new ContentVariant("fr-ca", string.Empty), Cultures),
            Is.EqualTo(new[] { new ContentVariant("fr", string.Empty), ContentVariant.Default }));

    [Test]
    public void ChainFor_NullCultures_Throws()
        => Assert.Throws<ArgumentNullException>(() => ContentVariantFallback.ChainFor(ContentVariant.Default, null!));
}
