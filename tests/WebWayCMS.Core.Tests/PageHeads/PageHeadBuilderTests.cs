using Microsoft.AspNetCore.Http;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Attributes;
using WebWayCMS.Controllers;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Data.Services.Variants;
using WebWayCMS.Hosting;
using WebWayCMS.Interfaces;
using WebWayCMS.Linking;
using WebWayCMS.Media;
using WebWayCMS.Models.Image;
using WebWayCMS.Pages;
using WebWayCMS.Routing;

namespace WebWayCMS.Core.Tests.PageHeads;

[TestFixture]
public class PageHeadBuilderTests
{
    private static readonly Guid ImageId = Guid.NewGuid();

    private IPublicUrlBuilder _urls = null!;
    private IImageReader _images = null!;
    private PageHeadBuilder _builder = null!;

    [SetUp]
    public void SetUp()
    {
        _urls = Substitute.For<IPublicUrlBuilder>();
        _urls.Absolute(Arg.Any<string>()).Returns(c => "https://site.test" + c.Arg<string>());
        _images = Substitute.For<IImageReader>();
        _builder = new PageHeadBuilder(_urls, socialImages: new ImageSocialImageSource(_images));
    }

    private static PageDTO Page(string title = "About us")
        => new() { Version = new ContentVersion { Title = title } };

    private static DefaultHttpContext Context(PageDTO? page, object? config, string path = "/about")
    {
        var context = new DefaultHttpContext();
        context.Request.Path = path;
        if (page != null)
            context.Items[CMSRouteTransformer.PageDataItemKey] = page;
        if (config != null)
            context.Items[CMSRouteTransformer.PageConfigItemKey] = config;
        return context;
    }

    private sealed class PlainConfig
    {
        public string? SeoTitle { get; set; } = "ignored: not a PageConfiguration";
    }

    [Test]
    public void Constructor_NullDependencies_Throw()
    {
        Assert.Multiple(() =>
        {
            Assert.That(() => new PageHeadBuilder(null!, socialImages: new ImageSocialImageSource(_images)), Throws.ArgumentNullException);
            Assert.That(() => new PageHeadBuilder(_urls, socialImages: new ImageSocialImageSource(null!)), Throws.ArgumentNullException);
        });
    }

    [Test]
    public void BuildAsync_NullContext_Throws()
    {
        Assert.That(() => _builder.BuildAsync(null!, null), Throws.ArgumentNullException);
    }

    [Test]
    public async Task BuildAsync_NoCmsPage_OnlyTheViewTitle()
    {
        var head = await _builder.BuildAsync(Context(null, null), "  Simple Route  ");

        Assert.That(head, Is.EqualTo(new PageHead { Title = "Simple Route" }));
    }

    [Test]
    public async Task BuildAsync_NoCmsPageNoTitle_Empty()
    {
        var head = await _builder.BuildAsync(Context(null, null), null);

        Assert.That(head, Is.EqualTo(new PageHead()));
    }

    [Test]
    public async Task BuildAsync_ConfigWithoutTheBase_UsesTheDefaults()
    {
        var head = await _builder.BuildAsync(Context(Page(), new PlainConfig()), null);

        Assert.Multiple(() =>
        {
            Assert.That(head.Title, Is.EqualTo("About us"));
            Assert.That(head.Description, Is.Empty);
            Assert.That(head.Keywords, Is.Empty);
            Assert.That(head.Robots, Is.Empty);
            Assert.That(head.CanonicalUrl, Is.EqualTo("https://site.test/about"));
            Assert.That(head.OgType, Is.EqualTo("website"));
            Assert.That(head.OgTitle, Is.EqualTo("About us"));
            Assert.That(head.OgDescription, Is.Empty);
            Assert.That(head.OgImageUrl, Is.Empty);
            Assert.That(head.OgImageAlt, Is.Empty);
            Assert.That(head.TwitterCard, Is.EqualTo("summary"));
            Assert.That(head.AdditionalHeadHtml, Is.Empty);
            Assert.That(head.Css, Is.Empty);
        });
        await _images.DidNotReceiveWithAnyArgs().GetViewModelByNodeIdAsync(default);
    }

    [Test]
    public async Task BuildAsync_ViewTitle_WinsOverThePageTitle()
    {
        var head = await _builder.BuildAsync(Context(Page(), new GenericPageConfiguration()), "Page Controller Tests");

        Assert.That(head.Title, Is.EqualTo("Page Controller Tests"));
    }

    [Test]
    public async Task BuildAsync_SeoFields_AreUsedTrimmed()
    {
        var config = new GenericPageConfiguration
        {
            SeoTitle = " SEO title ",
            MetaDescription = " The description ",
            Keywords = " a, b ",
            CanonicalUrl = " https://example.test/canonical?x=1 ",
            NoIndex = true,
            NoFollow = true
        };

        var head = await _builder.BuildAsync(Context(Page(), config), "View title");

        Assert.Multiple(() =>
        {
            Assert.That(head.Title, Is.EqualTo("SEO title"));
            Assert.That(head.Description, Is.EqualTo("The description"));
            Assert.That(head.Keywords, Is.EqualTo("a, b"));
            Assert.That(head.Robots, Is.EqualTo("noindex, nofollow"));
            Assert.That(head.CanonicalUrl, Is.EqualTo("https://example.test/canonical?x=1"));
            Assert.That(head.OgTitle, Is.EqualTo("SEO title"));
            Assert.That(head.OgDescription, Is.EqualTo("The description"));
        });
    }

    [Test]
    public async Task BuildAsync_PlainHttpCanonical_IsKept()
    {
        var config = new PageConfiguration { CanonicalUrl = "http://example.test/page" };

        var head = await _builder.BuildAsync(Context(Page(), config), null);

        Assert.That(head.CanonicalUrl, Is.EqualTo("http://example.test/page"));
    }

    [TestCase(true, false, "noindex")]
    [TestCase(false, true, "nofollow")]
    [TestCase(false, false, "")]
    public async Task BuildAsync_Robots_FromTheCheckboxes(bool noIndex, bool noFollow, string expected)
    {
        var config = new PageConfiguration { NoIndex = noIndex, NoFollow = noFollow };

        var head = await _builder.BuildAsync(Context(Page(), config), null);

        Assert.That(head.Robots, Is.EqualTo(expected));
    }

    [TestCase("javascript:alert(1)")]
    [TestCase("ftp://example.test/file")]
    [TestCase("/relative/path")]
    [TestCase("   ")]
    public async Task BuildAsync_CanonicalNotAbsoluteHttp_FallsBackToThePageUrl(string configured)
    {
        var config = new PageConfiguration { CanonicalUrl = configured };

        var head = await _builder.BuildAsync(Context(Page(), config), null);

        Assert.That(head.CanonicalUrl, Is.EqualTo("https://site.test/about"));
    }

    [Test]
    public async Task BuildAsync_RequestWithNoPath_CanonicalIsTheRoot()
    {
        var head = await _builder.BuildAsync(Context(Page(), null, path: ""), null);

        Assert.That(head.CanonicalUrl, Is.EqualTo("https://site.test/"));
    }

    [Test]
    public async Task BuildAsync_SocialFields_WinOverTheSeoOnes()
    {
        var config = new PageConfiguration
        {
            SeoTitle = "SEO",
            MetaDescription = "Meta",
            SocialTitle = "Social",
            SocialDescription = "Shared"
        };

        var head = await _builder.BuildAsync(Context(Page(), config), null);

        Assert.Multiple(() =>
        {
            Assert.That(head.OgTitle, Is.EqualTo("Social"));
            Assert.That(head.OgDescription, Is.EqualTo("Shared"));
        });
    }

    [Test]
    public async Task BuildAsync_SocialImage_IsAbsoluteWithAltAndALargeCard()
    {
        _images.GetViewModelByNodeIdAsync(ImageId, Arg.Any<CancellationToken>())
            .Returns(new ImageViewModel { BlobHash = "abc", OriginalFileName = "hero.png", AltText = " A hero " });
        var config = new PageConfiguration { SocialImageNodeId = ImageId };

        var head = await _builder.BuildAsync(Context(Page(), config), null);

        Assert.Multiple(() =>
        {
            Assert.That(head.OgImageUrl, Is.EqualTo("https://site.test/media/abc/hero.png"));
            Assert.That(head.OgImageAlt, Is.EqualTo("A hero"));
            Assert.That(head.TwitterCard, Is.EqualTo("summary_large_image"));
        });
    }

    [Test]
    public async Task BuildAsync_SocialImageMissing_NoImage()
    {
        _images.GetViewModelByNodeIdAsync(ImageId, Arg.Any<CancellationToken>()).Returns((ImageViewModel?)null);
        var config = new PageConfiguration { SocialImageNodeId = ImageId };

        var head = await _builder.BuildAsync(Context(Page(), config), null);

        Assert.Multiple(() =>
        {
            Assert.That(head.OgImageUrl, Is.Empty);
            Assert.That(head.TwitterCard, Is.EqualTo("summary"));
        });
    }

    [Test]
    public async Task BuildAsync_SocialImageWithNoBlob_NoImage()
    {
        _images.GetViewModelByNodeIdAsync(ImageId, Arg.Any<CancellationToken>()).Returns(new ImageViewModel());
        var config = new PageConfiguration { SocialImageNodeId = ImageId };

        var head = await _builder.BuildAsync(Context(Page(), config), null);

        Assert.That(head.OgImageUrl, Is.Empty);
    }

    [Test]
    public async Task BuildAsync_EmptySocialImageId_IsNotLookedUp()
    {
        var config = new PageConfiguration { SocialImageNodeId = Guid.Empty };

        var head = await _builder.BuildAsync(Context(Page(), config), null);

        Assert.That(head.OgImageUrl, Is.Empty);
        await _images.DidNotReceiveWithAnyArgs().GetViewModelByNodeIdAsync(default);
    }

    [Test]
    public async Task BuildAsync_HeadMarkupAndCss_AreSanitized()
    {
        var config = new PageConfiguration
        {
            Meta = """<meta name="author" content="Ann"><script>alert(1)</script>""",
            Style = "body{color:red}</style><script>alert(1)</script>"
        };

        var head = await _builder.BuildAsync(Context(Page(), config), null);

        Assert.Multiple(() =>
        {
            Assert.That(head.AdditionalHeadHtml, Does.Contain("<meta name=\"author\" content=\"Ann\">"));
            Assert.That(head.AdditionalHeadHtml, Does.Not.Contain("script"));
            Assert.That(head.Css, Does.Not.Contain("</style>"));
        });
    }

    [Test]
    public async Task BuildAsync_DraftPreview_IsNoindexWithNoCanonical()
    {
        var context = Context(Page(), new PageConfiguration { CanonicalUrl = "https://example.test/x" }, "/_preview/1");
        context.Items[PreviewConstants.DraftRequestItemKey] = true;

        var head = await _builder.BuildAsync(context, null);

        Assert.Multiple(() =>
        {
            Assert.That(head.Robots, Is.EqualTo("noindex, nofollow"));
            Assert.That(head.CanonicalUrl, Is.Empty);
        });
    }

    [Test]
    public async Task BuildAsync_DraftMarkNotTrue_IsNotAPreview()
    {
        var context = Context(Page(), null);
        context.Items[PreviewConstants.DraftRequestItemKey] = false;

        var head = await _builder.BuildAsync(context, null);

        Assert.That(head.Robots, Is.Empty);
    }

    [Test]
    public async Task BuildAsync_SnapshotPreview_IsNoindexWithNoCanonical()
    {
        var context = Context(Page(), null, "/_preview/1/history/2");
        context.Items[PreviewConstants.SnapshotRequestItemKey] = new object();

        var head = await _builder.BuildAsync(context, null);

        Assert.Multiple(() =>
        {
            Assert.That(head.Robots, Is.EqualTo("noindex, nofollow"));
            Assert.That(head.CanonicalUrl, Is.Empty);
        });
    }

    private sealed class FixedReadContext(params ContentVariant[] entries) : IContentReadContext
    {
        private readonly ContentVariantChain _chain = new(entries);

        public ContentReadMode Mode => ContentReadMode.Published;
        public string Culture => _chain.Entries[0].Culture;
        public string Segment => _chain.Entries[0].Segment;
        public ContentVariantChain Variants => _chain;
    }

    private static PageHeadBuilder WithCultures(
        IPublicUrlBuilder urls, IImageReader images, ICMSRouteService routes, params string[] requestedEntries)
    {
        var cultures = Substitute.For<ISiteContext>();
        cultures.Cultures.Returns(new List<SiteCultureInfo>
        {
            new("en-us", true, 0),
            new("fr", false, 1)
        });
        var readContext = requestedEntries.Length == 0
            ? new FixedReadContext(ContentVariant.Default)
            : new FixedReadContext(requestedEntries.Select(e => new ContentVariant(e, string.Empty)).ToArray());
        return new PageHeadBuilder(urls, new CmsLinkBuilder(readContext, cultures), cultures, routes, socialImages: new ImageSocialImageSource(images));
    }

    private static (PageDTO Page, Guid PageId, ICMSRouteService Routes) RoutedPage(params CMSRouteDTO[] rows)
    {
        var page = Page();
        var pageId = Guid.NewGuid();
        page.Version.Node = new ContentNode { Id = pageId };
        var routes = Substitute.For<ICMSRouteService>();
        routes.GetByOwningContentAsync(pageId, Arg.Any<CancellationToken>()).Returns(rows.ToList());
        return (page, pageId, routes);
    }

    [Test]
    public async Task BuildAsync_EnabledCultures_EmitsHreflangAlternatesAndXDefault()
    {
        var page = Page();
        var pageId = Guid.NewGuid();
        page.Version.Node = new ContentNode { Id = pageId };
        var routes = Substitute.For<ICMSRouteService>();
        routes.GetByOwningContentAsync(pageId, Arg.Any<CancellationToken>()).Returns(new List<CMSRouteDTO>
        {
            new() { Pattern = "/about", Culture = string.Empty },
            new() { Pattern = "/a-propos", Culture = "fr" }
        });
        var builder = WithCultures(_urls, _images, routes);

        var head = await builder.BuildAsync(Context(page, null), null);

        Assert.Multiple(() =>
        {
            Assert.That(head.AlternatesHtml, Does.Contain("hreflang=\"en-us\""));
            Assert.That(head.AlternatesHtml, Does.Contain("href=\"https://site.test/about\""));
            Assert.That(head.AlternatesHtml, Does.Contain("hreflang=\"fr\""));
            Assert.That(head.AlternatesHtml, Does.Contain("href=\"https://site.test/fr/a-propos\""));
            Assert.That(head.AlternatesHtml, Does.Contain("hreflang=\"x-default\""));
        });
    }

    [Test]
    public async Task BuildAsync_AdminOnlyCulture_GetsNoAlternateButThePublicOnesDo()
    {
        // An admin-only culture has no visitor URLs, so it never appears in hreflang links.
        var (page, _, routes) = RoutedPage(
            new CMSRouteDTO { Pattern = "/about", Culture = string.Empty },
            new CMSRouteDTO { Pattern = "/a-propos", Culture = "fr" },
            new CMSRouteDTO { Pattern = "/acerca", Culture = "es" });
        var cultures = Substitute.For<ISiteContext>();
        cultures.Cultures.Returns(new List<SiteCultureInfo>
        {
            new("en-us", true, 0),
            new("fr", false, 1),
            new("es", false, 2, IsPublic: false)
        });
        var readContext = new FixedReadContext(ContentVariant.Default);
        var builder = new PageHeadBuilder(_urls, new CmsLinkBuilder(readContext, cultures), cultures, routes, socialImages: new ImageSocialImageSource(_images));

        var head = await builder.BuildAsync(Context(page, null), null);

        Assert.Multiple(() =>
        {
            Assert.That(head.AlternatesHtml, Does.Contain("hreflang=\"en-us\""));
            Assert.That(head.AlternatesHtml, Does.Contain("hreflang=\"fr\""));
            Assert.That(head.AlternatesHtml, Does.Not.Contain("hreflang=\"es\""));
            Assert.That(head.AlternatesHtml, Does.Contain("x-default"));
        });
    }

    [Test]
    public async Task BuildAsync_PreviewWithCultures_EmitsNoAlternates()
    {
        var page = Page();
        page.Version.Node = new ContentNode { Id = Guid.NewGuid() };
        var routes = Substitute.For<ICMSRouteService>();
        var builder = WithCultures(_urls, _images, routes);
        var context = Context(page, null);
        context.Items[PreviewConstants.DraftRequestItemKey] = true;

        var head = await builder.BuildAsync(context, null);

        Assert.That(head.AlternatesHtml, Is.Empty);
    }

    [Test]
    public async Task BuildAsync_NoRoutes_EmitsNoAlternates()
    {
        var page = Page();
        var pageId = Guid.NewGuid();
        page.Version.Node = new ContentNode { Id = pageId };
        var routes = Substitute.For<ICMSRouteService>();
        routes.GetByOwningContentAsync(pageId, Arg.Any<CancellationToken>()).Returns(new List<CMSRouteDTO>());
        var builder = WithCultures(_urls, _images, routes);

        var head = await builder.BuildAsync(Context(page, null), null);

        Assert.That(head.AlternatesHtml, Is.Empty);
    }

    [Test]
    public async Task BuildAsync_CultureWithoutItsOwnRoute_UsesTheDefaultRowBehindThePrefix()
    {
        // An untranslated culture still gets its URL: it serves the default content through the fallback chain.
        var (page, _, routes) = RoutedPage(new CMSRouteDTO { Pattern = "/about", Culture = string.Empty });
        var builder = WithCultures(_urls, _images, routes);

        var head = await builder.BuildAsync(Context(page, null), null);

        Assert.That(head.AlternatesHtml, Does.Contain("hreflang=\"fr\" href=\"https://site.test/fr/about\""));
    }

    [Test]
    public async Task BuildAsync_NoDefaultRow_SkipsTheDefaultCultureAndXDefault()
    {
        var (page, _, routes) = RoutedPage(new CMSRouteDTO { Pattern = "/a-propos", Culture = "fr" });
        var builder = WithCultures(_urls, _images, routes);

        var head = await builder.BuildAsync(Context(page, null), null);

        Assert.Multiple(() =>
        {
            Assert.That(head.AlternatesHtml, Does.Contain("hreflang=\"fr\""));
            Assert.That(head.AlternatesHtml, Does.Not.Contain("hreflang=\"en-us\""));
            Assert.That(head.AlternatesHtml, Does.Not.Contain("x-default"));
        });
    }

    [Test]
    public async Task BuildAsync_ThePagesOwnRouteMatched_UsesItsRows()
    {
        var (page, pageId, routes) = RoutedPage(
            new CMSRouteDTO { Pattern = "/about", Culture = string.Empty },
            new CMSRouteDTO { Pattern = "/a-propos", Culture = "fr" });
        var builder = WithCultures(_urls, _images, routes);
        var context = Context(page, null, "/fr/a-propos");
        context.Items[CMSRouteTransformer.RouteDataItemKey] = new CMSRouteDTO { OwningContentNodeId = pageId };

        var head = await builder.BuildAsync(context, null);

        Assert.That(head.AlternatesHtml, Does.Contain("hreflang=\"fr\" href=\"https://site.test/fr/a-propos\""));
    }

    [Test]
    public async Task BuildAsync_RouteWithoutAnOwner_UsesThePagesRows()
    {
        var (page, _, routes) = RoutedPage(new CMSRouteDTO { Pattern = "/about", Culture = string.Empty });
        var builder = WithCultures(_urls, _images, routes);
        var context = Context(page, null);
        context.Items[CMSRouteTransformer.RouteDataItemKey] = new CMSRouteDTO { OwningContentNodeId = null };

        var head = await builder.BuildAsync(context, null);

        Assert.That(head.AlternatesHtml, Does.Contain("hreflang=\"x-default\" href=\"https://site.test/about\""));
    }

    private static (DefaultHttpContext Context, PageHeadBuilder Builder) WidgetRoute(
        IPublicUrlBuilder urls, IImageReader images, Dictionary<string, IReadOnlyDictionary<string, string>>? reported,
        params CMSRouteDTO[] widgetRows)
    {
        var (page, _, routes) = RoutedPage(new CMSRouteDTO { Pattern = "/blog", Culture = string.Empty });
        var widgetId = Guid.NewGuid();
        routes.GetByOwningContentAsync(widgetId, Arg.Any<CancellationToken>()).Returns(widgetRows.ToList());
        var context = Context(page, null, "/fr/blogue/mon-article");
        context.Items[CMSRouteTransformer.RouteDataItemKey] = new CMSRouteDTO { OwningContentNodeId = widgetId };
        if (reported != null)
            WidgetRouteAlternates.Set(context, reported);
        return (context, WithCultures(urls, images, routes));
    }

    private static IReadOnlyDictionary<string, string> Slug(string slug) => new Dictionary<string, string> { ["slug"] = slug };

    [Test]
    public async Task BuildAsync_WidgetRoute_FillsEachCulturesRowWithItsReportedValues()
    {
        var (context, builder) = WidgetRoute(_urls, _images,
            new() { [string.Empty] = Slug("my-article"), ["fr"] = Slug("mon-article") },
            new CMSRouteDTO { Pattern = "/blog/{slug:regex(^[a-z0-9-]+$)}", Culture = string.Empty },
            new CMSRouteDTO { Pattern = "/blogue/{slug:regex(^[a-z0-9-]+$)}", Culture = "fr" });

        var head = await builder.BuildAsync(context, null);

        Assert.Multiple(() =>
        {
            Assert.That(head.AlternatesHtml, Does.Contain("hreflang=\"en-us\" href=\"https://site.test/blog/my-article\""));
            Assert.That(head.AlternatesHtml, Does.Contain("hreflang=\"fr\" href=\"https://site.test/fr/blogue/mon-article\""));
            Assert.That(head.AlternatesHtml, Does.Contain("hreflang=\"x-default\" href=\"https://site.test/blog/my-article\""));
        });
    }

    [Test]
    public async Task BuildAsync_WidgetRoute_UntranslatedCultureFallsBackToTheDefaultValuesAndRow()
    {
        var (context, builder) = WidgetRoute(_urls, _images,
            new() { [string.Empty] = Slug("my-article") },
            new CMSRouteDTO { Pattern = "/blog/{slug}", Culture = string.Empty });

        var head = await builder.BuildAsync(context, null);

        Assert.That(head.AlternatesHtml, Does.Contain("hreflang=\"fr\" href=\"https://site.test/fr/blog/my-article\""));
    }

    [Test]
    public async Task BuildAsync_WidgetRoute_ItemOnlyInATranslation_SkipsTheDefaultCultureAndXDefault()
    {
        var (context, builder) = WidgetRoute(_urls, _images,
            new() { ["fr"] = Slug("mon-article") },
            new CMSRouteDTO { Pattern = "/blog/{slug}", Culture = string.Empty });

        var head = await builder.BuildAsync(context, null);

        Assert.Multiple(() =>
        {
            Assert.That(head.AlternatesHtml, Does.Contain("hreflang=\"fr\" href=\"https://site.test/fr/blog/mon-article\""));
            Assert.That(head.AlternatesHtml, Does.Not.Contain("en-us"));
            Assert.That(head.AlternatesHtml, Does.Not.Contain("x-default"));
        });
    }

    [Test]
    public async Task BuildAsync_WidgetRoute_NothingReported_EmitsNoAlternates()
    {
        var (context, builder) = WidgetRoute(_urls, _images, null,
            new CMSRouteDTO { Pattern = "/blog/{slug}", Culture = string.Empty });

        var head = await builder.BuildAsync(context, null);

        Assert.That(head.AlternatesHtml, Is.Empty);
    }

    [Test]
    public async Task BuildAsync_WidgetRoute_NoRowsOrUnfillablePattern_EmitsNoAlternates()
    {
        var (noRows, noRowsBuilder) = WidgetRoute(_urls, _images, new() { [string.Empty] = Slug("a") });
        var (unfillable, unfillableBuilder) = WidgetRoute(_urls, _images, new() { [string.Empty] = Slug("a") },
            new CMSRouteDTO { Pattern = "/blog/{id}", Culture = string.Empty });

        var none = await noRowsBuilder.BuildAsync(noRows, null);
        var missing = await unfillableBuilder.BuildAsync(unfillable, null);

        Assert.Multiple(() =>
        {
            Assert.That(none.AlternatesHtml, Is.Empty);
            Assert.That(missing.AlternatesHtml, Is.Empty);
        });
    }

    [Test]
    public async Task BuildAsync_WidgetRoute_LateReportFromRouteValues_EmitsAlternates()
    {
        // A layout-zone widget renders after the head: the head falls back to the matched route values.
        var (context, builder) = WidgetRoute(_urls, _images, null,
            new CMSRouteDTO { Pattern = "/blog/{slug}", Culture = string.Empty },
            new CMSRouteDTO { Pattern = "/blogue/{slug}", Culture = "fr" });
        context.Request.RouteValues["slug"] = "mon-article";

        var head = await builder.BuildAsync(context, null);

        Assert.Multiple(() =>
        {
            Assert.That(head.AlternatesHtml, Does.Contain("hreflang=\"en-us\" href=\"https://site.test/blog/mon-article\""));
            Assert.That(head.AlternatesHtml, Does.Contain("hreflang=\"fr\" href=\"https://site.test/fr/blogue/mon-article\""));
            Assert.That(head.AlternatesHtml, Does.Contain("hreflang=\"x-default\""));
        });
    }

    private sealed class FakeRoutableWidget : IRoutableViewComponent
    {
        public string ComponentName => "Fake";
        public Guid RouteOwnerId { get; set; }
        public IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>>? Report { get; set; }

        public Task<IReadOnlyList<CMSRouteDTO>> GenerateRoutesAsync(
            string parentRoute, Guid contentZoneItemNodeId, WidgetDisplayMode displayMode, CancellationToken ct)
            => Task.FromResult<IReadOnlyList<CMSRouteDTO>>([]);

        public Task<IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>>?> ResolveRouteAlternatesAsync(
            Guid contentZoneItemNodeId, IReadOnlyDictionary<string, string> routeValues, CancellationToken ct)
            => Task.FromResult(Report);
    }

    private (DefaultHttpContext Context, PageHeadBuilder Builder, Guid WidgetId) LateWidgetRoute(
        FakeRoutableWidget widget, ContentZoneItemDTO? item, params CMSRouteDTO[] widgetRows)
    {
        var widgetId = widget.RouteOwnerId;
        var zones = Substitute.For<IContentZoneService>();
        zones.GetItemByNodeIdAsync(widgetId, Arg.Any<CancellationToken>()).Returns(item);
        var (page, _, routes) = RoutedPage(new CMSRouteDTO { Pattern = "/blog", Culture = string.Empty });
        routes.GetByOwningContentAsync(widgetId, Arg.Any<CancellationToken>()).Returns(widgetRows.ToList());
        var context = Context(page, null, "/blog/mon-article");
        context.Items[CMSRouteTransformer.RouteDataItemKey] = new CMSRouteDTO { OwningContentNodeId = widgetId };
        context.Request.RouteValues["slug"] = "route-slug";
        context.Request.RouteValues["empty"] = null;
        var site = Site();
        var builder = new PageHeadBuilder(_urls,
            new CmsLinkBuilder(new FixedReadContext(ContentVariant.Default), site), site, routes, [widget], zones, socialImages: new ImageSocialImageSource(_images));
        return (context, builder, widgetId);
    }

    private sealed class MinimalRoutable : IRoutableViewComponent
    {
        public string ComponentName => "Minimal";

        public Task<IReadOnlyList<CMSRouteDTO>> GenerateRoutesAsync(
            string parentRoute, Guid contentZoneItemNodeId, WidgetDisplayMode displayMode, CancellationToken ct)
            => Task.FromResult<IReadOnlyList<CMSRouteDTO>>([]);
    }

    [Test]
    public async Task RoutableWidget_DefaultResolveRouteAlternates_ReturnsNull()
    {
        IRoutableViewComponent widget = new MinimalRoutable();

        var result = await widget.ResolveRouteAlternatesAsync(Guid.NewGuid(), new Dictionary<string, string>(), CancellationToken.None);

        Assert.That(result, Is.Null);
    }

    private static ISiteContext Site()
    {
        var site = Substitute.For<ISiteContext>();
        site.Cultures.Returns(new List<SiteCultureInfo> { new("en-us", true, 0), new("fr", false, 1) });
        return site;
    }

    [Test]
    public async Task BuildAsync_WidgetRoute_LateReportFromRegisteredWidget_IsUsed()
    {
        var widget = new FakeRoutableWidget
        {
            Report = new Dictionary<string, IReadOnlyDictionary<string, string>>
            {
                [string.Empty] = Slug("widget-article"),
                ["fr"] = Slug("article-fr"),
            },
        };
        widget.RouteOwnerId = Guid.NewGuid();
        var item = new ContentZoneItemDTO { ComponentName = "Fake", Version = new ContentVersion { Node = new ContentNode { Id = widget.RouteOwnerId } } };
        var (context, builder, _) = LateWidgetRoute(widget, item,
            new CMSRouteDTO { Pattern = "/blog/{slug}", Culture = string.Empty },
            new CMSRouteDTO { Pattern = "/blogue/{slug}", Culture = "fr" });

        var head = await builder.BuildAsync(context, null);

        Assert.Multiple(() =>
        {
            Assert.That(head.AlternatesHtml, Does.Contain("https://site.test/blog/widget-article"));
            Assert.That(head.AlternatesHtml, Does.Contain("https://site.test/fr/blogue/article-fr"));
        });
    }

    [Test]
    public async Task BuildAsync_WidgetRoute_RegisteredWidgetReturnsNothing_FallsBackToRouteValues()
    {
        var widget = new FakeRoutableWidget { Report = null, RouteOwnerId = Guid.NewGuid() };
        var (context, builder, _) = LateWidgetRoute(widget, null,
            new CMSRouteDTO { Pattern = "/blog/{slug}", Culture = string.Empty });

        var head = await builder.BuildAsync(context, null);

        Assert.Multiple(() =>
        {
            Assert.That(head.AlternatesHtml, Does.Contain("https://site.test/blog/route-slug"));
            Assert.That(head.AlternatesHtml, Does.Contain("hreflang=\"en-us\""));
        });
    }

    [Test]
    public async Task BuildAsync_WithoutAPublicAddress_ThePageStillRenders_WithARelativeCanonical()
    {
        _urls.Absolute(Arg.Any<string>()).Returns(_ => throw new InvalidOperationException("no address"));

        var head = await _builder.BuildAsync(Context(Page(), null), null);

        Assert.That(head!.CanonicalUrl, Is.EqualTo("/about"));
    }
}
