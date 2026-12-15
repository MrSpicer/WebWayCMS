using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Admin.Variants;
using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Data.Services.Variants;
using WebWayCMS.Services.Variants;

namespace WebWayCMS.Core.Tests;

[TestFixture]
public class ContentVariantScopeFilterTests
{
    private static IAdminVariantAxis SegmentAxis(params string[] values)
    {
        var axis = Substitute.For<IAdminVariantAxis>();
        axis.Name.Returns("segment");
        axis.GetOptions().Returns(values.Select(v => new AdminVariantAxisOption { Value = v, Label = v }).ToList());
        return axis;
    }

    private static ContentVariantScopeFilter Filter(params IAdminVariantAxis[] axes)
    {
        var site = Substitute.For<ISiteContext>();
        site.Cultures.Returns([new SiteCultureInfo("en-us", true, 0), new SiteCultureInfo("fr-ca", false, 1)]);
        return new ContentVariantScopeFilter(site, axes);
    }

    private static async Task<HttpContext> RunAsync(string path, string query, params IAdminVariantAxis[] axes)
    {
        var http = new DefaultHttpContext();
        http.Request.Path = path;
        http.Request.QueryString = new QueryString(query);
        var executing = new ActionExecutingContext(
            new ActionContext(http, new RouteData(), new ActionDescriptor()),
            [], new Dictionary<string, object?>(), new object());
        await Filter(axes).OnActionExecutionAsync(executing, () => Task.FromResult<ActionExecutedContext>(null!));
        return http;
    }

    [TestCase("/wadmin/pages/edit/1")]
    [TestCase("/api/contentzones/items")]
    public async Task OnActionExecutionAsync_AdminSurface_PinsTheWriteVariant(string path)
    {
        var http = await RunAsync(path, "?culture=fr-ca");

        Assert.Multiple(() =>
        {
            Assert.That(http.Items[ContentVariantScope.ItemKey], Is.EqualTo(new ContentVariant("fr-ca", string.Empty)));
            Assert.That(http.Items[CmsRequestCulture.ItemKey], Is.EqualTo("fr-ca"));
        });
    }

    [TestCase("/about")]
    [TestCase("/")]
    [TestCase("/wadminx")]
    [TestCase("/_preview/00000000-0000-0000-0000-000000000001")]
    public async Task OnActionExecutionAsync_PublicPage_IgnoresTheQueryCulture(string path)
    {
        var http = await RunAsync(path, "?culture=fr-ca");

        Assert.Multiple(() =>
        {
            Assert.That(http.Items.ContainsKey(ContentVariantScope.ItemKey), Is.False);
            Assert.That(http.Items.ContainsKey(CmsRequestCulture.ItemKey), Is.False);
        });
    }

    [Test]
    public async Task OnActionExecutionAsync_KnownSegment_PinsIt()
    {
        var http = await RunAsync("/wadmin/pages/edit/1", "?culture=fr-ca&segment=seg", SegmentAxis("seg"));

        Assert.That(http.Items[ContentVariantScope.ItemKey], Is.EqualTo(new ContentVariant("fr-ca", "seg")));
    }

    [TestCase("unknown")]
    [TestCase("xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx")]
    public async Task OnActionExecutionAsync_UnknownOrOverlongSegment_LeavesTheDefaultVariant(string segment)
    {
        var http = await RunAsync($"/wadmin/pages/edit/1?segment={segment}", "", SegmentAxis("seg", new string('x', 65)));

        Assert.Multiple(() =>
        {
            Assert.That(http.Items.ContainsKey(ContentVariantScope.ItemKey), Is.False);
            Assert.That(http.Items.ContainsKey(CmsRequestCulture.ItemKey), Is.False);
        });
    }

    [TestCase("?culture=not%20a%20tag")]
    [TestCase("?culture=de")]
    [TestCase("?culture=en-us&segment=")]
    public async Task OnActionExecutionAsync_InvalidOrDefaultVariant_LeavesTheDefaultVariant(string query)
    {
        var http = await RunAsync("/wadmin/pages/edit/1", query, SegmentAxis("default-ok"));

        Assert.That(http.Items.ContainsKey(ContentVariantScope.ItemKey), Is.False);
    }

    [Test]
    public async Task OnActionExecutionAsync_DefaultCultureTagWithAKnownSegment_PinsTheDefaultCultureAndSegment()
    {
        var http = await RunAsync("/wadmin/pages/edit/1", "?culture=en-us&segment=default-ok", SegmentAxis("default-ok"));

        Assert.Multiple(() =>
        {
            Assert.That(http.Items[ContentVariantScope.ItemKey], Is.EqualTo(new ContentVariant(string.Empty, "default-ok")));
            Assert.That(http.Items.ContainsKey(CmsRequestCulture.ItemKey), Is.False);
        });
    }
}
