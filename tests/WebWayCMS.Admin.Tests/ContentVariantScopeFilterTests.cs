using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Admin.Variants;
using WebWayCMS.Controllers.Admin.Handlers;
using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Data.Services.Variants;
using WebWayCMS.Services.Variants;

namespace WebWayCMS.Core.Tests;

[TestFixture]
public class ContentVariantScopeFilterTests
{
    private static IContentVariantAxis SegmentAxis(params string[] values)
    {
        var axis = Substitute.For<IContentVariantAxis>();
        axis.Name.Returns("segment");
        axis.GetOptions().Returns(values.Select(v => new ContentVariantAxisOption { Value = v, Label = v }).ToList());
        return axis;
    }

    private static ContentVariantScopeFilter Filter(params IContentVariantAxis[] axes)
        => Filter(null, null, axes);

    private static ContentVariantScopeFilter Filter(
        IAdminHandlerRegistry? registry, IContentVariantScope? scope, params IContentVariantAxis[] axes)
    {
        var site = Substitute.For<ISiteContext>();
        site.Cultures.Returns([new SiteCultureInfo("en-us", true, 0), new SiteCultureInfo("fr-ca", false, 1)]);
        return new ContentVariantScopeFilter(site, axes, scope, registry);
    }

    private static async Task<HttpContext> RunAsync(string path, string query, params IContentVariantAxis[] axes)
        => await RunAsync(path, query, null, null, null, null, axes);

    private static async Task<HttpContext> RunAsync(
        string path, string query,
        IAdminHandlerRegistry? registry, IContentVariantScope? scope,
        string? contentType, string? controller, params IContentVariantAxis[] axes)
        => await RunAsync(path, query, registry, scope, contentType, controller, action: null, axes);

    private static async Task<HttpContext> RunAsync(
        string path, string query,
        IAdminHandlerRegistry? registry, IContentVariantScope? scope,
        string? contentType, string? controller, string? action, params IContentVariantAxis[] axes)
    {
        var http = new DefaultHttpContext();
        http.Request.Path = path;
        http.Request.QueryString = new QueryString(query);
        var routeData = new RouteData();
        if (contentType != null)
            routeData.Values["contentType"] = contentType;
        if (controller != null)
            routeData.Values["controller"] = controller;
        if (action != null)
            routeData.Values["action"] = action;
        var executing = new ActionExecutingContext(
            new ActionContext(http, routeData, new ActionDescriptor()),
            [], new Dictionary<string, object?>(), new object());
        await Filter(registry, scope, axes).OnActionExecutionAsync(executing, () => Task.FromResult<ActionExecutedContext>(null!));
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

    [Test]
    public async Task OnActionExecutionAsync_KnownSegment_PinsIt_EvenWhileTheSelectedSegmentIsInScope()
    {
        var scope = new ContentVariantScope();
        var axis = Substitute.For<IContentVariantAxis>();
        axis.Name.Returns("segment");
        axis.GetOptions().Returns(_ => scope.Current == ContentVariant.Default
            ? [new ContentVariantAxisOption { Value = "other", Label = "other" }]
            : []);

        HttpContext http;
        using (scope.Use(new ContentVariant("fr-ca", "current")))
            http = await RunAsync("/wadmin/pages/edit/1", "?segment=other", null, scope, null, null, axis);

        Assert.That(http.Items[ContentVariantScope.ItemKey], Is.EqualTo(new ContentVariant(string.Empty, "other")));
    }

    [TestCase("widgets", null, null)]
    [TestCase("cmsroutes", null, null)]
    [TestCase("contentzones", null, null)]
    [TestCase(null, "AdminContentZone", "ZoneEdit")]
    public async Task OnActionExecutionAsync_CultureNeutralScreen_IgnoresTheSelectionAndClearsAPinnedVariant(
        string? contentType, string? controller, string? action)
    {
        var handler = Substitute.For<IAdminCrudHandler>();
        handler.IsCultureNeutral.Returns(true);
        var registry = Substitute.For<IAdminHandlerRegistry>();
        registry.GetHandler(Arg.Any<string>()).Returns((IAdminCrudHandler?)null);
        if (contentType != null)
            registry.GetHandler(contentType).Returns(handler);

        var http = new DefaultHttpContext();
        http.Request.Path = "/wadmin/widgets";
        http.Request.QueryString = new QueryString("?culture=fr-ca");
        http.Items[ContentVariantScope.ItemKey] = new ContentVariant("fr-ca", string.Empty);
        var routeData = new RouteData();
        if (contentType != null)
            routeData.Values["contentType"] = contentType;
        if (controller != null)
            routeData.Values["controller"] = controller;
        if (action != null)
            routeData.Values["action"] = action;
        var executing = new ActionExecutingContext(
            new ActionContext(http, routeData, new ActionDescriptor()),
            [], new Dictionary<string, object?>(), new object());

        await Filter(registry, null).OnActionExecutionAsync(executing, () => Task.FromResult<ActionExecutedContext>(null!));

        Assert.Multiple(() =>
        {
            Assert.That(http.Items.ContainsKey(ContentVariantScope.ItemKey), Is.False);
            Assert.That(http.Items.ContainsKey(CmsRequestCulture.ItemKey), Is.False);
        });
    }


    [Test]
    public async Task OnActionExecutionAsync_CookieSelection_PinsTheVariantWithoutQuery()
    {
        var site = Substitute.For<ISiteContext>();
        site.Cultures.Returns([new SiteCultureInfo("en-us", true, 0), new SiteCultureInfo("fr-ca", false, 1)]);
        var http = new DefaultHttpContext();
        http.Request.Path = "/wadmin/pages/edit/1";
        http.Request.Headers.Cookie = $"{AdminCultureSelection.CookieName}=fr-ca";
        var executing = new ActionExecutingContext(
            new ActionContext(http, new RouteData(), new ActionDescriptor()),
            [], new Dictionary<string, object?>(), new object());

        await new ContentVariantScopeFilter(site).OnActionExecutionAsync(executing, () => Task.FromResult<ActionExecutedContext>(null!));

        Assert.Multiple(() =>
        {
            Assert.That(http.Items[ContentVariantScope.ItemKey], Is.EqualTo(new ContentVariant("fr-ca", string.Empty)));
            Assert.That(http.Items[CmsRequestCulture.ItemKey], Is.EqualTo("fr-ca"));
        });
    }

    [Test]
    public async Task OnActionExecutionAsync_PostedCulture_OverridesTheCookieSelection()
    {
        var http = await RunWithCookieAsync("?culture=en-us", cookie: "fr-ca", formCulture: null);

        Assert.Multiple(() =>
        {
            Assert.That(http.Items.ContainsKey(ContentVariantScope.ItemKey), Is.False);
            Assert.That(http.Items.ContainsKey(CmsRequestCulture.ItemKey), Is.False);
        });
    }

    [Test]
    public async Task OnActionExecutionAsync_PostedDefaultTag_OverridesAFrenchCookieAndClearsMiddlewareVariant()
    {
        var http = await RunWithCookieAsync("?culture=en-us", cookie: "fr-ca", formCulture: null);

        Assert.Multiple(() =>
        {
            Assert.That(http.Items.ContainsKey(ContentVariantScope.ItemKey), Is.False);
            Assert.That(http.Items.ContainsKey(CmsRequestCulture.ItemKey), Is.False);
        });
    }

    [Test]
    public async Task OnActionExecutionAsync_PostedFormCulture_OverridesTheCookieSelection()
    {
        var http = await RunWithCookieAsync("", cookie: "fr-ca", formCulture: "en-us");

        Assert.Multiple(() =>
        {
            Assert.That(http.Items.ContainsKey(ContentVariantScope.ItemKey), Is.False);
            Assert.That(http.Items.ContainsKey(CmsRequestCulture.ItemKey), Is.False);
        });
    }

    [Test]
    public async Task OnActionExecutionAsync_CookieCultureWithASegment_CombinesBoth()
    {
        var http = await RunWithCookieAsync("?segment=seg", cookie: "fr-ca", formCulture: null, SegmentAxis("seg"));

        Assert.That(http.Items[ContentVariantScope.ItemKey], Is.EqualTo(new ContentVariant("fr-ca", "seg")));
    }

    [Test]
    public async Task OnActionExecutionAsync_TransformerPinnedVariant_IsNotOverruled()
    {
        var site = Substitute.For<ISiteContext>();
        site.Cultures.Returns([new SiteCultureInfo("en-us", true, 0), new SiteCultureInfo("fr-ca", false, 1)]);
        var http = new DefaultHttpContext();
        http.Request.Path = "/wadmin/pages/edit/1";
        http.Request.QueryString = new QueryString("?culture=en-us");
        ContentVariantScope.PinRequest(http, new ContentVariant("fr-ca", string.Empty));
        var executing = new ActionExecutingContext(
            new ActionContext(http, new RouteData(), new ActionDescriptor()),
            [], new Dictionary<string, object?>(), new object());

        await new ContentVariantScopeFilter(site).OnActionExecutionAsync(executing, () => Task.FromResult<ActionExecutedContext>(null!));

        Assert.That(http.Items[ContentVariantScope.ItemKey], Is.EqualTo(new ContentVariant("fr-ca", string.Empty)));
    }

    [Test]
    public async Task OnActionExecutionAsync_InvalidPostedCulture_FallsBackToTheCookieSelection()
    {
        var http = await RunWithCookieAsync("?culture=de", cookie: "fr-ca", formCulture: null);

        Assert.That(http.Items[ContentVariantScope.ItemKey], Is.EqualTo(new ContentVariant("fr-ca", string.Empty)));
    }

    private static async Task<HttpContext> RunWithCookieAsync(
        string query, string cookie, string? formCulture, params IContentVariantAxis[] axes)
    {
        var site = Substitute.For<ISiteContext>();
        site.Cultures.Returns([new SiteCultureInfo("en-us", true, 0), new SiteCultureInfo("fr-ca", false, 1)]);
        var http = new DefaultHttpContext();
        http.Request.Path = "/wadmin/pages/edit/1";
        http.Request.QueryString = new QueryString(query);
        http.Request.Headers.Cookie = $"{AdminCultureSelection.CookieName}={cookie}";
        if (formCulture != null)
        {
            http.Request.ContentType = "application/x-www-form-urlencoded";
            http.Request.Form = new FormCollection(new Dictionary<string, Microsoft.Extensions.Primitives.StringValues>
            {
                [ContentVariantScopeFilter.CultureKey] = formCulture,
            });
        }
        // The middleware pins the cookie selection before the filter runs; the filter may override it.
        var selection = AdminCultureSelection.ResolveSelection(cookie, site.Cultures);
        if (selection != null)
        {
            http.Items[AdminCultureSelection.SelectionItemKey] = selection;
            var variant = AdminCultureSelection.VariantFor(selection, site.Cultures);
            if (variant != ContentVariant.Default)
            {
                http.Items[ContentVariantScope.ItemKey] = variant;
                http.Items[CmsRequestCulture.ItemKey] = variant.Culture;
            }
        }
        var executing = new ActionExecutingContext(
            new ActionContext(http, new RouteData(), new ActionDescriptor()),
            [], new Dictionary<string, object?>(), new object());
        await new ContentVariantScopeFilter(site, axes).OnActionExecutionAsync(executing, () => Task.FromResult<ActionExecutedContext>(null!));
        return http;
    }

    [Test]
    public async Task OnActionExecutionAsync_TranslatableContentType_PinsTheVariant()
    {
        var handler = Substitute.For<IAdminCrudHandler>();
        handler.IsCultureNeutral.Returns(false);
        var registry = Substitute.For<IAdminHandlerRegistry>();
        registry.GetHandler("pages").Returns(handler);

        var http = await RunAsync("/wadmin/pages/edit/1", "?culture=fr-ca", registry, null, "pages", null);

        Assert.That(http.Items[ContentVariantScope.ItemKey], Is.EqualTo(new ContentVariant("fr-ca", string.Empty)));
    }

    [Test]
    public void Constructor_NullSite_Throws()
        => Assert.That(() => new ContentVariantScopeFilter(null!), Throws.ArgumentNullException);

    [Test]
    public void IsAdminSurface_NoPath_IsFalse()
        => Assert.That(ContentVariantScopeFilter.IsAdminSurface(default), Is.False);
}
