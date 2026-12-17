using Microsoft.AspNetCore.Http;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Data.Services.Variants;

namespace WebWayCMS.Host.Tests;

[TestFixture]
public class AdminCultureMiddlewareTests
{
    private static readonly SiteCultureInfo English = new("en-us", true, 0);
    private static readonly SiteCultureInfo French = new("fr-ca", false, 1);
    private static readonly SiteCultureInfo[] Cultures = [English, French];

    private static ISiteContext Site(params SiteCultureInfo[] cultures)
    {
        var site = Substitute.For<ISiteContext>();
        site.Cultures.Returns(cultures.ToList());
        return site;
    }

    private static async Task<(HttpContext Context, bool NextCalled)> RunAsync(
        string path, string? cookie = null, params SiteCultureInfo[] cultures)
    {
        var context = new DefaultHttpContext();
        context.Request.Path = path;
        if (cookie != null)
            context.Request.Headers.Cookie = $"{AdminCultureSelection.CookieName}={cookie}";
        var nextCalled = false;
        var middleware = new AdminCultureMiddleware(_ =>
        {
            nextCalled = true;
            return Task.CompletedTask;
        });

        await middleware.InvokeAsync(context, Site(cultures));
        return (context, nextCalled);
    }

    [Test]
    public void Constructor_Null_Throws()
        => Assert.That(() => new AdminCultureMiddleware(null!), Throws.ArgumentNullException);

    [Test]
    public void InvokeAsync_NullArguments_Throw()
    {
        var middleware = new AdminCultureMiddleware(_ => Task.CompletedTask);

        Assert.Multiple(() =>
        {
            Assert.That(() => middleware.InvokeAsync(null!, Site(Cultures)), Throws.ArgumentNullException);
            Assert.That(() => middleware.InvokeAsync(new DefaultHttpContext(), null!), Throws.ArgumentNullException);
        });
    }

    [TestCase("/wadmin")]
    [TestCase("/wadmin/pages")]
    [TestCase("/api/contentzones/items")]
    public async Task InvokeAsync_AdminContentSurface_ValidCookie_SetsSelectionCultureAndVariant(string path)
    {
        var (context, nextCalled) = await RunAsync(path, "fr-ca", Cultures);

        Assert.Multiple(() =>
        {
            Assert.That(nextCalled, Is.True);
            Assert.That(context.Items[AdminCultureSelection.SelectionItemKey], Is.EqualTo("fr-ca"));
            Assert.That(context.Items[ContentVariantScope.ItemKey], Is.EqualTo(new ContentVariant("fr-ca", string.Empty)));
            Assert.That(context.Items[CmsRequestCulture.ItemKey], Is.EqualTo("fr-ca"));
        });
    }

    [TestCase("/Identity/Account/Login")]
    [TestCase("/Identity/Account/Manage/Index")]
    public async Task InvokeAsync_Identity_ValidCookie_SetsSelectionOnly(string path)
    {
        var (context, _) = await RunAsync(path, "fr-ca", Cultures);

        Assert.Multiple(() =>
        {
            Assert.That(context.Items[AdminCultureSelection.SelectionItemKey], Is.EqualTo("fr-ca"));
            Assert.That(context.Items.ContainsKey(ContentVariantScope.ItemKey), Is.False);
            Assert.That(context.Items.ContainsKey(CmsRequestCulture.ItemKey), Is.False);
        });
    }

    [Test]
    public async Task InvokeAsync_DefaultCultureSelection_SetsSelectionButNoVariant()
    {
        var (context, _) = await RunAsync("/wadmin/pages", "en-us", Cultures);

        Assert.Multiple(() =>
        {
            Assert.That(context.Items[AdminCultureSelection.SelectionItemKey], Is.EqualTo("en-us"));
            Assert.That(context.Items.ContainsKey(ContentVariantScope.ItemKey), Is.False);
            Assert.That(context.Items.ContainsKey(CmsRequestCulture.ItemKey), Is.False);
        });
    }

    [TestCase(null)]
    [TestCase("de")]
    [TestCase("not a tag")]
    public async Task InvokeAsync_UnknownOrMissingCookie_FallsBackToTheDefaultCulture(string? cookie)
    {
        var (context, _) = await RunAsync("/wadmin/pages", cookie, Cultures);

        Assert.Multiple(() =>
        {
            Assert.That(context.Items[AdminCultureSelection.SelectionItemKey], Is.EqualTo("en-us"));
            Assert.That(context.Items.ContainsKey(ContentVariantScope.ItemKey), Is.False);
        });
    }

    [Test]
    public async Task InvokeAsync_NoEnabledCultures_RecordsNoSelection()
    {
        var (context, nextCalled) = await RunAsync("/wadmin/pages", "fr-ca");

        Assert.Multiple(() =>
        {
            Assert.That(nextCalled, Is.True);
            Assert.That(context.Items.ContainsKey(AdminCultureSelection.SelectionItemKey), Is.False);
            Assert.That(context.Items.ContainsKey(ContentVariantScope.ItemKey), Is.False);
        });
    }

    [TestCase("/about")]
    [TestCase("/fr-ca/about")]
    [TestCase("/wadminx")]
    [TestCase("/apix")]
    [TestCase("/Identity2")]
    [TestCase("/_preview/00000000-0000-0000-0000-000000000001")]
    public async Task InvokeAsync_PublicOrLookalikePath_IgnoresTheCookie(string path)
    {
        var (context, nextCalled) = await RunAsync(path, "fr-ca", Cultures);

        Assert.Multiple(() =>
        {
            Assert.That(nextCalled, Is.True);
            Assert.That(context.Items.ContainsKey(AdminCultureSelection.SelectionItemKey), Is.False);
            Assert.That(context.Items.ContainsKey(ContentVariantScope.ItemKey), Is.False);
            Assert.That(context.Items.ContainsKey(CmsRequestCulture.ItemKey), Is.False);
        });
    }

    [TestCase("/wadmin", true)]
    [TestCase("/wadmin/pages", true)]
    [TestCase("/api", true)]
    [TestCase("/api/media", true)]
    [TestCase("/Identity", true)]
    [TestCase("/Identity/Account/Login", true)]
    [TestCase("/wadminx", false)]
    [TestCase("/apix", false)]
    [TestCase("/Identity2", false)]
    public void CoversPath_MatchesAdminSurfacesOnSegmentBoundaries(string path, bool expected)
        => Assert.That(AdminCultureMiddleware.CoversPath(path), Is.EqualTo(expected));
}
