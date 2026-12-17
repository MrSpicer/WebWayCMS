using Microsoft.AspNetCore.Http;

using NUnit.Framework;

using WebWayCMS.Data.Services.Variants;

namespace WebWayCMS.Data.Tests.Variants;

[TestFixture]
public class ContentVariantScopeTests
{
    private static ContentVariant Fr => new("fr", string.Empty);

    private static IHttpContextAccessor Accessor(HttpContext? context) => new HttpContextAccessor { HttpContext = context };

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

    [Test]
    public void Current_WithoutUse_ReadsTheRequestWideItem()
    {
        var context = new DefaultHttpContext();
        context.Items[ContentVariantScope.ItemKey] = Fr;
        var scope = new ContentVariantScope(Accessor(context));

        Assert.That(scope.Current, Is.EqualTo(Fr));
    }

    [Test]
    public void Current_AnExplicitUseWinsOverTheRequestWideItem()
    {
        var context = new DefaultHttpContext();
        context.Items[ContentVariantScope.ItemKey] = new ContentVariant("de", string.Empty);
        var scope = new ContentVariantScope(Accessor(context));

        using (scope.Use(Fr))
            Assert.That(scope.Current, Is.EqualTo(Fr));
    }

    [Test]
    public void Current_NoHttpContext_IsTheDefaultVariant()
        => Assert.That(new ContentVariantScope(Accessor(null)).Current, Is.EqualTo(ContentVariant.Default));

    [Test]
    public void PinRequest_SetsTheRequestWideVariantAndMarksItPinned()
    {
        var context = new DefaultHttpContext();
        ContentVariantScope.PinRequest(context, Fr);

        Assert.Multiple(() =>
        {
            Assert.That(context.Items[ContentVariantScope.ItemKey], Is.EqualTo(Fr));
            Assert.That(ContentVariantScope.IsPinned(context), Is.True);
            Assert.That(ContentVariantScope.IsPinned(new DefaultHttpContext()), Is.False);
        });
    }
}
