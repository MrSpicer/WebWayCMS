using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Attributes;
using WebWayCMS.ContentZones;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;
using WebWayCMS.Interfaces;
using WebWayCMS.Models.Article;
using WebWayCMS.ViewComponents;
using WebWayCMS.Widgets.Configuration;
using WebWayCMS.Widgets.ViewComponents;

namespace WebWayCMS.Widgets.Tests;

/// <summary>The article a slug selects is the Article widget's runtime subject, inferred from its view model (what nested widgets inherit).</summary>
[TestFixture]
public class ArticleViewComponentSubjectTests
{
    private const string WidgetRouteTokens = "{\"ParentPageNodeId\":\"6f1d3a1e-0000-0000-0000-000000000001\"}";

    private IArticleReader _articleModel = null!;
    private ArticleViewComponent _component = null!;
    private Guid _itemId;

    [SetUp]
    public void SetUp()
    {
        _articleModel = Substitute.For<IArticleReader>();
        _component = new ArticleViewComponent(_articleModel, Substitute.For<ICMSRouteService>());
        var widget = WidgetComponentHarness.Attach(_component);
        widget.Hit("Article", WidgetRenderMode.View, "default", "view.default");
        _itemId = Guid.NewGuid();
        _component.HttpContext.Items["CMS:RouteData"] = new CMSRouteDTO
        {
            OwningContentNodeId = _itemId, DataTokensJson = WidgetRouteTokens, Pattern = "/blog/{slug}"
        };
        _component.ViewContext.RouteData.Values["slug"] = "my-post";
    }

    private IReadOnlyList<WidgetContextSubject> ItemSubjects()
        => ((WidgetContext)_component.ViewData[WidgetContext.ViewDataKey]!).Frames[^1].Subjects;

    [Test]
    public async Task Single_SlugArticle_IsInferredAsTheRuntimeSubject_BeforeTheConfiguredOne()
    {
        var article = new ArticleViewModel { NodeId = Guid.NewGuid() };
        var configured = Guid.NewGuid();
        _articleModel.GetBySlugAsync("my-post", Arg.Any<CancellationToken>()).Returns(article);

        await _component.InvokeAsync(new ArticleContentZoneConfiguration { ArticleId = configured, ZoneItemNodeId = _itemId });

        Assert.That(ItemSubjects(), Is.EqualTo(new[]
        {
            new WidgetContextSubject(article.NodeId!.Value, null),
            new WidgetContextSubject(configured, "articles", "ArticleId")
        }));
    }

    [Test]
    public async Task ListDetail_SlugArticle_IsInferredAsTheRuntimeSubject_AndTheListStaysConfigured()
    {
        var listId = Guid.NewGuid();
        var article = new ArticleViewModel { NodeId = Guid.NewGuid(), ArticleListId = listId };
        _articleModel.GetBySlugAsync("my-post", Arg.Any<CancellationToken>()).Returns(article);

        await _component.InvokeAsync(new ArticleContentZoneConfiguration
        {
            ArticleListId = listId,
            ZoneItemNodeId = _itemId,
            Metadata = new WidgetMetadata { DisplayMode = WidgetDisplayMode.List }
        });

        Assert.That(ItemSubjects(), Is.EqualTo(new[]
        {
            new WidgetContextSubject(article.NodeId!.Value, null),
            new WidgetContextSubject(listId, "articlelists", "ArticleListId")
        }));
    }
}
