using Microsoft.AspNetCore.Http;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Controllers;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Data.Services.Variants;
using WebWayCMS.Hosting;
using WebWayCMS.Linking;
using WebWayCMS.Models.Image;
using WebWayCMS.Pages;
using WebWayCMS.Routing;

namespace WebWayCMS.Core.Tests.PageHeads;

[TestFixture]
public class PageHeadBuilderTests
{
    private static readonly Guid ImageId = Guid.NewGuid();

    private IPublicUrlBuilder _urls = null!;
    private IImageModel _images = null!;
    private PageHeadBuilder _builder = null!;

    [SetUp]
    public void SetUp()
    {
        _urls = Substitute.For<IPublicUrlBuilder>();
        _urls.Absolute(Arg.Any<string>()).Returns(c => "https://site.test" + c.Arg<string>());
        _images = Substitute.For<IImageModel>();
        _builder = new PageHeadBuilder(_urls, _images);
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
            Assert.That(() => new PageHeadBuilder(null!, _images), Throws.ArgumentNullException);
            Assert.That(() => new PageHeadBuilder(_urls, null!), Throws.ArgumentNullException);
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
        IPublicUrlBuilder urls, IImageModel images, ICMSRouteService routes, params string[] requestedEntries)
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
        return new PageHeadBuilder(urls, images, new CmsLinkBuilder(readContext, cultures), cultures, routes);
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
}
