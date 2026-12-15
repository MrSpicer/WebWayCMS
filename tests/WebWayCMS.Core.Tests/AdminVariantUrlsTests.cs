using NUnit.Framework;

using WebWayCMS.Admin.Variants;
using WebWayCMS.Data.Services.Variants;

namespace WebWayCMS.Core.Tests;

[TestFixture]
public class AdminVariantUrlsTests
{
    private static readonly ContentVariant French = new("fr-ca", string.Empty);

    [Test]
    public void WithVariant_DefaultVariant_LeavesTheUrlUnchanged()
    {
        Assert.That(AdminVariantUrls.WithVariant("/wadmin/pages?list=1", ContentVariant.Default),
            Is.EqualTo("/wadmin/pages?list=1"));
    }

    [Test]
    public void WithVariant_AddsTheVariantToAQueryUrl()
    {
        Assert.That(AdminVariantUrls.WithVariant("/wadmin/pages?list=1", French),
            Is.EqualTo("/wadmin/pages?list=1&culture=fr-ca"));
    }

    [Test]
    public void WithVariant_AddsTheVariantToAUrlWithoutAQuery()
    {
        Assert.That(AdminVariantUrls.WithVariant("/wadmin/pages", new ContentVariant("fr-ca", "seg")),
            Is.EqualTo("/wadmin/pages?culture=fr-ca&segment=seg"));
    }

    [Test]
    public void WithVariant_ReplacesAnExistingCultureRatherThanDuplicatingIt()
    {
        var url = AdminVariantUrls.WithVariant("/wadmin/pages?culture=de&list=1", French);

        Assert.Multiple(() =>
        {
            Assert.That(url, Is.EqualTo("/wadmin/pages?list=1&culture=fr-ca"));
            Assert.That(url, Does.Not.Contain("culture=de"));
        });
    }

    [Test]
    public void WithVariant_KeepsAFragmentAtTheEnd()
    {
        Assert.That(AdminVariantUrls.WithVariant("/wadmin/pages#preview", French),
            Is.EqualTo("/wadmin/pages?culture=fr-ca#preview"));
    }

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
}
