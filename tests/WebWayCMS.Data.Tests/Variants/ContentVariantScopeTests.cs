using NUnit.Framework;

using WebWayCMS.Data.Services.Variants;

namespace WebWayCMS.Data.Tests.Variants;

[TestFixture]
public class ContentVariantScopeTests
{
    private static ContentVariant Fr => new("fr", string.Empty);

    [Test]
    public void Current_WithoutUse_IsTheDefaultVariant()
    {
        Assert.That(new ContentVariantScope().Current, Is.EqualTo(ContentVariant.Default));
    }

    [Test]
    public void Use_MakesTheVariantCurrent_AndDisposeRestoresThePrevious()
    {
        var scope = new ContentVariantScope();

        using (scope.Use(Fr))
            Assert.That(scope.Current, Is.EqualTo(Fr));

        Assert.That(scope.Current, Is.EqualTo(ContentVariant.Default));
    }

    [Test]
    public void Use_Nests()
    {
        var scope = new ContentVariantScope();
        var de = new ContentVariant("de", string.Empty);

        using (scope.Use(Fr))
        using (scope.Use(de))
            Assert.That(scope.Current, Is.EqualTo(de));

        Assert.Multiple(() =>
        {
            Assert.That(scope.Current, Is.EqualTo(ContentVariant.Default));
            using (scope.Use(Fr))
                Assert.That(scope.Current, Is.EqualTo(Fr));
        });
    }
}
