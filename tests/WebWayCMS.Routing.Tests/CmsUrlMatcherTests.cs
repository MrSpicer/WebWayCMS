using System.Text.Json;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Pages;

namespace WebWayCMS.Routing.Tests;

[TestFixture]
public class CmsUrlMatcherTests
{
    private sealed class Settings
    {
        public string? Color { get; set; }
    }

    private static readonly Guid PageNode = Guid.NewGuid();

    private ICMSRouteService _routes = null!;
    private IPageControllerRegistry _pageTypes = null!;
    private IContentStore<PageDTO> _pages = null!;
    private ISiteContext _site = null!;
    private CmsUrlMatcher _matcher = null!;

    [SetUp]
    public void SetUp()
    {
        _routes = Substitute.For<ICMSRouteService>();
        _pageTypes = Substitute.For<IPageControllerRegistry>();
        _pageTypes.GetByNameAsync("Blog", Arg.Any<CancellationToken>())
            .Returns(new PageControllerInfo { Name = "Blog", ConfigurationType = typeof(Settings) });
        _pages = Substitute.For<IContentStore<PageDTO>>();
        _site = Substitute.For<ISiteContext>();
        _site.Cultures.Returns([new("en", true, 0), new("fr", false, 1), new("de", false, 2, IsPublic: false)]);
        _matcher = new CmsUrlMatcher(_routes, _pageTypes, _pages, _site);
    }

    private void Route(string owner, Guid? ownerId, string controller = "Blog", string tokens = "{}")
        => _routes.MatchRouteAsync("/blog/one", Arg.Any<CancellationToken>()).Returns(new CMSRouteMatchResult
        {
            Route = new CMSRouteDTO
            {
                Pattern = "/blog/{slug}", OwningContentType = owner, OwningContentNodeId = ownerId, DataTokensJson = tokens,
                DefaultsJson = JsonSerializer.Serialize(new Dictionary<string, string> { ["controller"] = controller, ["action"] = "Show" }),
            },
            RouteValues = new Dictionary<string, string> { ["slug"] = "one" },
        });

    [Test]
    public void Constructor_RequiresItsServices()
    {
        Assert.Multiple(() =>
        {
            Assert.That(() => new CmsUrlMatcher(null!, _pageTypes, _pages), Throws.ArgumentNullException);
            Assert.That(() => new CmsUrlMatcher(_routes, null!, _pages), Throws.ArgumentNullException);
            Assert.That(() => new CmsUrlMatcher(_routes, _pageTypes, null!), Throws.ArgumentNullException);
        });
    }

    [TestCase(null, "", "/", false)]
    [TestCase("/", "", "/", false)]
    [TestCase("/Blog/One/", "", "/blog/one", false)]
    [TestCase("/FR", "fr", "/", false)]
    [TestCase("/fr/Blog", "fr", "/blog", false)]
    [TestCase("/fr/wadmin/users", "fr", "/wadmin/users", true)]
    [TestCase("/wadmin", "", "/wadmin", false)]
    [TestCase("/en/blog", "", "/en/blog", false)]
    [TestCase("/de/blog", "", "/de/blog", false)]
    public void Read_SplitsAPublicCultureOff(string? path, string culture, string rest, bool unreachable)
        => Assert.That(_matcher.Read(path), Is.EqualTo(new CmsUrlPath(culture, rest, unreachable)));

    [Test]
    public void Read_WithoutASite_KeepsThePath()
        => Assert.That(new CmsUrlMatcher(_routes, _pageTypes, _pages).Read("/fr/blog"), Is.EqualTo(new CmsUrlPath("", "/fr/blog", false)));

    [Test]
    public async Task MatchAsync_AWidgetsRoute_IsThePageTheWidgetIsOn_WithItsSettings()
    {
        Route("articles", Guid.NewGuid(), tokens: $$"""{"ParentPageNodeId":"{{PageNode}}"}""");
        var page = new PageDTO { ControllerName = "Blog", ConfigurationJson = """{"color":"red"}""" };
        _pages.GetAsync(PageNode, Arg.Any<CancellationToken>()).Returns(page);

        var match = await _matcher.MatchAsync("/blog/one");

        Assert.Multiple(() =>
        {
            Assert.That(match!.Page, Is.SameAs(page));
            Assert.That((match.ControllerName, match.Action), Is.EqualTo(("Blog", "Show")));
            Assert.That(match.PageType!.Name, Is.EqualTo("Blog"));
            Assert.That(((Settings)match.Configuration!).Color, Is.EqualTo("red"));
            Assert.That(match.RouteValues["slug"], Is.EqualTo("one"));
            Assert.That(match.MissingPageNodeId, Is.Null);
        });
    }

    [Test]
    public async Task MatchAsync_APageThatIsNotVisible_IsNamedAsMissing()
    {
        Route("Page", PageNode);

        var match = await _matcher.MatchAsync("/blog/one");

        Assert.Multiple(() =>
        {
            Assert.That(match!.MissingPageNodeId, Is.EqualTo(PageNode));
            Assert.That(match.Page, Is.Null);
        });
    }

    [Test]
    public async Task MatchAsync_ACodeRoute_NamesNoPage()
    {
        Route("CodeBased", null, "Media");

        var match = await _matcher.MatchAsync("/blog/one");

        Assert.Multiple(() =>
        {
            Assert.That(match!.ControllerName, Is.EqualTo("Media"));
            Assert.That((match.Page, match.PageType), Is.EqualTo(((PageDTO?)null, (PageControllerInfo?)null)));
        });
    }

    [Test]
    public async Task MatchAsync_NoRoute_OrAnUnknownPageType_IsNothing()
    {
        Route("Host", null, "Gone");

        var unknown = await _matcher.MatchAsync("/blog/one");
        var none = await _matcher.MatchAsync("/nowhere");

        Assert.That((unknown, none), Is.EqualTo(((CmsUrlMatch?)null, (CmsUrlMatch?)null)));
    }
}
