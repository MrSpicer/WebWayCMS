using NUnit.Framework;

using WebWayCMS.Admin.Variants;
using WebWayCMS.Data.Services.Variants;

namespace WebWayCMS.Core.Tests;

[TestFixture]
public class AdminVariantUrlsTests
{
    private static readonly ContentVariant French = new("fr-ca", string.Empty);
    private static readonly ContentVariant FrenchSegment = new("fr-ca", "seg");

    [Test]
    public void WithVariant_DefaultVariant_LeavesTheUrlUnchanged()
    {
        Assert.That(AdminVariantUrls.WithVariant("/wadmin/pages?list=1", ContentVariant.Default),
            Is.EqualTo("/wadmin/pages?list=1"));
    }

    [Test]
    public void WithVariant_AddsOnlyTheSegmentOnAnItemScreen()
    {
        Assert.That(AdminVariantUrls.WithVariant("/wadmin/pages/edit/1?list=1", FrenchSegment),
            Is.EqualTo("/wadmin/pages/edit/1?list=1&segment=seg"));
    }

    [Test]
    public void WithVariant_NeverAddsTheCulture()
        => Assert.That(AdminVariantUrls.WithVariant("/wadmin/pages/edit/1", French),
            Is.EqualTo("/wadmin/pages/edit/1"));

    [Test]
    public void WithVariant_ListPath_DropsTheSegment()
        => Assert.That(AdminVariantUrls.WithVariant("/wadmin/pages", FrenchSegment), Is.EqualTo("/wadmin/pages"));

    [Test]
    public void WithVariant_ReplacesAnExistingVariantQuery()
    {
        var url = AdminVariantUrls.WithVariant("/wadmin/pages/edit/1?culture=de&segment=old&list=1", FrenchSegment);

        Assert.Multiple(() =>
        {
            Assert.That(url, Is.EqualTo("/wadmin/pages/edit/1?list=1&segment=seg"));
            Assert.That(url, Does.Not.Contain("culture=de"));
        });
    }

    [Test]
    public void WithVariant_KeepsAFragmentAtTheEnd()
        => Assert.That(AdminVariantUrls.WithVariant("/wadmin/pages/edit/1#preview", FrenchSegment),
            Is.EqualTo("/wadmin/pages/edit/1?segment=seg#preview"));

    [Test]
    public void WithoutVariant_DropsTheVariantAndTheNamedKeys_KeepingTheRest()
    {
        var url = AdminVariantUrls.WithoutVariant("/wadmin/pages/edit/1?culture=fr&segment=vip&from=blank&returnUrl=%2Fx#top", "from");

        Assert.Multiple(() =>
        {
            Assert.That(url, Is.EqualTo("/wadmin/pages/edit/1?returnUrl=%2Fx#top"));
            Assert.That(AdminVariantUrls.WithoutVariant(string.Empty), Is.Empty);
            Assert.That(AdminVariantUrls.WithoutVariant("/a"), Is.EqualTo("/a"));
        });
    }

    [Test]
    public void WithoutCulture_RemovesCulture_KeepsSegmentAndExtraQuery()
    {
        Assert.Multiple(() =>
        {
            Assert.That(AdminVariantUrls.WithoutCulture("/wadmin/pages/edit/1?culture=fr&segment=vip&from=blank", "from"),
                Is.EqualTo("/wadmin/pages/edit/1?segment=vip"));
            Assert.That(AdminVariantUrls.WithoutCulture(string.Empty), Is.Empty);
            Assert.That(AdminVariantUrls.WithoutCulture("/a"), Is.EqualTo("/a"));
        });
    }

    [Test]
    public void WithCulture_ReplacesCulture_KeepsSegmentAndExtraQuery()
    {
        Assert.Multiple(() =>
        {
            Assert.That(AdminVariantUrls.WithCulture("/wadmin/pages/edit/1?culture=fr&segment=vip", "en-us"),
                Is.EqualTo("/wadmin/pages/edit/1?segment=vip&culture=en-us"));
            Assert.That(AdminVariantUrls.WithCulture(string.Empty, "en-us"), Is.Empty);
            Assert.That(AdminVariantUrls.WithCulture("/a", " "), Is.EqualTo("/a"));
        });
    }

    [Test]
    public void WithVariant_EmptyUrl_IsReturnedAsIs()
        => Assert.That(AdminVariantUrls.WithVariant(string.Empty, new ContentVariant("fr", "seg")), Is.Empty);

    [TestCase("/wadmin", true)]
    [TestCase("/wadmin/pages", true)]
    [TestCase("/wadmin/pages/edit", false)]
    [TestCase("/other", false)]
    [TestCase("/other/pages", false)]
    [TestCase("/", false)]
    public void IsListPath_IsTheDashboardOrAnIndex(string path, bool expected)
        => Assert.That(AdminVariantUrls.IsListPath(path), Is.EqualTo(expected));
}
