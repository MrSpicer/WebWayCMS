using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Services.ContentWriting;

namespace WebWayCMS.Core.Tests.ContentWriting;

[TestFixture]
public class ContentWriteHandlerRegistryTests
{
    private static IContentWriteHandler Handler(string contentType)
    {
        var handler = Substitute.For<IContentWriteHandler>();
        handler.ContentType.Returns(contentType);
        return handler;
    }

    [Test]
    public void Ctor_NullHandlers_Throws()
        => Assert.That(() => new ContentWriteHandlerRegistry(null!), Throws.ArgumentNullException);

    [Test]
    public void Ctor_TwoHandlersShareAKey_Throws()
        => Assert.That(() => new ContentWriteHandlerRegistry([Handler("pages"), Handler("Pages")]), Throws.ArgumentException);

    [Test]
    public void GetHandler_FindsByKeyIgnoringCase_ElseNull()
    {
        var pages = Handler("pages");
        var registry = new ContentWriteHandlerRegistry([pages]);

        Assert.Multiple(() =>
        {
            Assert.That(registry.GetHandler("PAGES"), Is.SameAs(pages));
            Assert.That(registry.GetHandler("nope"), Is.Null);
            Assert.That(registry.All, Is.EqualTo(new[] { pages }));
        });
    }
}
