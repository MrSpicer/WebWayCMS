using Microsoft.AspNetCore.Http;

using NUnit.Framework;

using WebWayCMS.Linking;

namespace WebWayCMS.Core.Tests.Linking;

[TestFixture]
public class WidgetRouteAlternatesTests
{
    private static readonly Dictionary<string, string> Values = new() { ["slug"] = "mon article", ["id"] = "7" };

    [Test]
    public void SetAndGet_RoundTripsThroughTheRequestItems()
    {
        var http = new DefaultHttpContext();
        var reported = new Dictionary<string, IReadOnlyDictionary<string, string>> { ["fr"] = Values };

        Assert.That(WidgetRouteAlternates.Get(http), Is.Null);
        WidgetRouteAlternates.Set(http, reported);
        Assert.That(WidgetRouteAlternates.Get(http), Is.SameAs(reported));
    }

    [Test]
    public void SetGetFill_NullArguments_Throw()
        => Assert.Multiple(() =>
        {
            Assert.That(() => WidgetRouteAlternates.Set(null!, new Dictionary<string, IReadOnlyDictionary<string, string>>()), Throws.ArgumentNullException);
            Assert.That(() => WidgetRouteAlternates.Set(new DefaultHttpContext(), null!), Throws.ArgumentNullException);
            Assert.That(() => WidgetRouteAlternates.Get(null!), Throws.ArgumentNullException);
            Assert.That(() => WidgetRouteAlternates.Fill(null!, Values), Throws.ArgumentNullException);
            Assert.That(() => WidgetRouteAlternates.Fill("/a", null!), Throws.ArgumentNullException);
        });

    [TestCase("/blog/{slug:regex(^[a-z0-9-]{1,5}$)}", "/blog/mon%20article")]
    [TestCase("/blog/{slug}", "/blog/mon%20article")]
    [TestCase("/blog/{*slug}", "/blog/mon%20article")]
    [TestCase("/blog/item-{id:int}/x", "/blog/item-7/x")]
    [TestCase("/blog/{missing?}", "/blog")]
    [TestCase("/{missing?}", "/")]
    [TestCase("/blog/{id=3}", "/blog/7")]
    [TestCase("/plain", "/plain")]
    public void Fill_ReplacesEveryParameter(string pattern, string expected)
        => Assert.That(WidgetRouteAlternates.Fill(pattern, Values), Is.EqualTo(expected));

    [TestCase("/blog/{missing}")]
    [TestCase("/blog/x-{missing?}")]
    [TestCase("/blog/{slug")]
    public void Fill_MissingRequiredValueOrBrokenPattern_ReturnsNull(string pattern)
        => Assert.That(WidgetRouteAlternates.Fill(pattern, Values), Is.Null);

    [Test]
    public void Fill_EmptyValue_CountsAsMissing()
        => Assert.That(WidgetRouteAlternates.Fill("/{slug}", new Dictionary<string, string> { ["slug"] = "" }), Is.Null);
}
