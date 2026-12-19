using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Primitives;

using NUnit.Framework;

using WebWayCMS.Admin.Variants;
using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Data.Services.Variants;

namespace WebWayCMS.Core.Tests;

[TestFixture]
public class AdminCultureUrlsTests
{
    private static readonly SiteCultureInfo English = new("en-us", true, 0);
    private static readonly SiteCultureInfo French = new("fr-ca", false, 1);
    private static readonly SiteCultureInfo[] Cultures = [English, French];

    private static DefaultHttpContext Http(string? queryCulture = null, string? formCulture = null, string? cookie = null)
    {
        var http = new DefaultHttpContext();
        if (queryCulture != null)
            http.Request.QueryString = QueryString.Create(ContentVariantScopeFilter.CultureKey, queryCulture);
        if (formCulture != null)
        {
            http.Request.ContentType = "application/x-www-form-urlencoded";
            http.Request.Form = new FormCollection(new Dictionary<string, StringValues>
            {
                [ContentVariantScopeFilter.CultureKey] = formCulture,
            });
        }
        if (cookie != null)
            http.Request.Headers.Cookie = $"{AdminCultureSelection.CookieName}={cookie}";
        return http;
    }

    [Test]
    public void CultureSwitchReturnUrl_IsTheCurrentPathAndQueryWithoutCulture()
    {
        var http = Http(queryCulture: "fr-ca");
        http.Request.Path = "/wadmin/pages/edit/1";
        http.Request.QueryString = new QueryString("?culture=fr-ca&segment=seg&from=blank");

        Assert.That(AdminCultureUrls.CultureSwitchReturnUrl(http),
            Is.EqualTo("/wadmin/pages/edit/1?segment=seg&from=blank"));
    }

    [TestCase("/wadmin/pages/other/123", "/wadmin/pages/other/123")]
    [TestCase("/wadmin/pages/edit/123", "/wadmin/pages/versions/123")]
    [TestCase("/wadmin/pages/edit/123?culture=fr&segment=seg", "/wadmin/pages/versions/123?segment=seg")]
    [TestCase("/wadmin/pages/versions/123", "/wadmin/pages/versions/123")]
    [TestCase("/wadmin/pages/versions/123/edit/456", "/wadmin/pages/versions/123")]
    [TestCase("/wadmin/contentzones/page/123", "/wadmin/pages/versions/123")]
    [TestCase("/wadmin/contentzones/layout/123", "/wadmin/pagelayouts/versions/123")]
    [TestCase("/wadmin/contentzones/page/123/history", "/wadmin/pages/versions/123")]
    [TestCase("/wadmin/contentzones/layout/123/history/entry/456", "/wadmin/pagelayouts/versions/123")]
    [TestCase("/wadmin/contentzoneitems/edit/123?segment=seg", "/wadmin/contentzoneitems/versions/123?segment=seg")]
    [TestCase("/wadmin/contentzones/zone-edit/123", "/wadmin/contentzones/zone-edit/123")]
    public void RedirectAfterCultureChange_ItemScreen_GoesToItsVersionHistory(string returnUrl, string expected)
        => Assert.That(AdminCultureUrls.RedirectAfterCultureChange(returnUrl), Is.EqualTo(expected));

    [TestCase("/wadmin", "/wadmin")]
    [TestCase("/wadmin?segment=seg", "/wadmin")]
    [TestCase("/wadmin/pages?culture=fr&segment=seg&list=abc", "/wadmin/pages?list=abc")]
    [TestCase("/wadmin/pages/create?segment=seg", "/wadmin/pages/create?segment=seg")]
    [TestCase("/wadmin/users?culture=fr", "/wadmin/users")]
    public void RedirectAfterCultureChange_ListOrOtherScreen_KeepsItsPath(string returnUrl, string expected)
        => Assert.That(AdminCultureUrls.RedirectAfterCultureChange(returnUrl), Is.EqualTo(expected));

    [Test]
    public void RedirectAfterCultureChange_ContentTypeCheck_OnlyRewritesContentTypeScreens()
    {
        Func<string, bool> isContentType = key => key is "pages" or "contentzoneitems";

        Assert.Multiple(() =>
        {
            Assert.That(AdminCultureUrls.RedirectAfterCultureChange("/wadmin/pages/edit/123?culture=fr", isContentType),
                Is.EqualTo("/wadmin/pages/versions/123"));
            Assert.That(AdminCultureUrls.RedirectAfterCultureChange("/wadmin/users/edit/123?culture=fr", isContentType),
                Is.EqualTo("/wadmin/users/edit/123"));
        });
    }

    [Test]
    public void RedirectAfterCultureChange_KeepsAFragment()
        => Assert.That(AdminCultureUrls.RedirectAfterCultureChange("/wadmin/pages/edit/123?segment=seg#top"),
            Is.EqualTo("/wadmin/pages/versions/123?segment=seg#top"));

    [Test]
    public void RedirectAfterCultureChange_RootAndEmptyInputs()
    {
        Assert.Multiple(() =>
        {
            Assert.That(AdminCultureUrls.RedirectAfterCultureChange("/"), Is.EqualTo("/"));
            Assert.That(AdminCultureUrls.RedirectAfterCultureChange("/wadmin/pages/edit/123#top"),
                Is.EqualTo("/wadmin/pages/versions/123#top"));
            Assert.That(AdminCultureUrls.RedirectAfterCultureChange("/wadmin/contentzones/zone-edit/123?segment=seg"),
                Is.EqualTo("/wadmin/contentzones/zone-edit/123?segment=seg"));
        });
    }

    [Test]
    public void CultureOverride_QueryThenForm_ComparedWithCookie()
    {
        Assert.Multiple(() =>
        {
            Assert.That(AdminCultureUrls.CultureOverride(Http(queryCulture: "en-us", cookie: "fr-ca"), Cultures), Is.EqualTo("en-us"));
            Assert.That(AdminCultureUrls.CultureOverride(Http(formCulture: "en-us", cookie: "fr-ca"), Cultures), Is.EqualTo("en-us"));
            Assert.That(AdminCultureUrls.CultureOverride(Http(queryCulture: "fr-ca", formCulture: "en-us", cookie: "fr-ca"), Cultures), Is.Null);
            Assert.That(AdminCultureUrls.CultureOverride(Http(queryCulture: "fr-ca", cookie: "fr-ca"), Cultures), Is.Null);
            Assert.That(AdminCultureUrls.CultureOverride(Http(cookie: "fr-ca"), Cultures), Is.Null);
            Assert.That(AdminCultureUrls.CultureOverride(Http(queryCulture: "de", cookie: "fr-ca"), Cultures), Is.Null);
        });
    }

    [Test]
    public void WithCultureOverride_OnlyAddsCultureWhenItDiffersFromTheCookie()
    {
        Assert.Multiple(() =>
        {
            Assert.That(AdminCultureUrls.WithCultureOverride("/wadmin/pages/edit/1?segment=seg", Http(queryCulture: "en-us", cookie: "fr-ca"), Cultures),
                Is.EqualTo("/wadmin/pages/edit/1?segment=seg&culture=en-us"));
            Assert.That(AdminCultureUrls.WithCultureOverride("/wadmin/pages", Http(queryCulture: "fr-ca", cookie: "fr-ca"), Cultures),
                Is.EqualTo("/wadmin/pages"));
        });
    }
}
