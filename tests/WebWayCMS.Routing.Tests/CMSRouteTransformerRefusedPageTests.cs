using System.Text.Json;

using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.Permissions;
using WebWayCMS.Routing;

namespace WebWayCMS.Routing.Tests;

/// <summary>A page the visitor may not view is not found, and the request says why, so an anonymous visitor can be asked to sign in.</summary>
[TestFixture]
public class CMSRouteTransformerRefusedPageTests
{
    private static readonly Guid PageNode = Guid.NewGuid();

    private ICMSRouteService _routeService = null!;
    private IContentStore<PageDTO> _pageStore = null!;
    private IContentPermissionFilters _filters = null!;

    [SetUp]
    public void SetUp()
    {
        _routeService = Substitute.For<ICMSRouteService>();
        _pageStore = Substitute.For<IContentStore<PageDTO>>();
        _pageStore.GetAsync(PageNode, Arg.Any<CancellationToken>()).Returns((PageDTO?)null);
        _filters = Substitute.For<IContentPermissionFilters>();
    }

    private CMSRouteTransformer Transformer(IContentPermissionFilters? filters)
        => new(_routeService, RegistrySubstitutes.PageControllers(), _pageStore, new CmsDeploymentOptions { IsAdminMode = true },
            readFilters: filters);

    private void Match(bool ownedByThePage)
    {
        var defaults = JsonSerializer.Serialize(new Dictionary<string, string> { { "controller", "MyPage" } });
        var route = ownedByThePage
            ? new CMSRouteDTO { Pattern = "/test", DefaultsJson = defaults, OwningContentType = "Page", OwningContentNodeId = PageNode }
            : new CMSRouteDTO
            {
                Pattern = "/test", DefaultsJson = defaults, OwningContentType = "articles",
                DataTokensJson = JsonSerializer.Serialize(new Dictionary<string, string> { { "ParentPageNodeId", PageNode.ToString() } }),
            };
        _routeService.MatchRouteAsync("/test", Arg.Any<CancellationToken>())
            .Returns(new CMSRouteMatchResult { Route = route, RouteValues = new Dictionary<string, string>() });
    }

    private static HttpContext Request()
    {
        var context = new DefaultHttpContext();
        context.Request.Path = "/test";
        return context;
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task TransformAsync_APageTheVisitorMayNotView_IsNotFound_AndMarked(bool ownedByThePage)
    {
        Match(ownedByThePage);
        _filters.WasRefused(PageNode).Returns(true);
        var context = Request();

        var result = await Transformer(_filters).TransformAsync(context, new RouteValueDictionary());

        Assert.Multiple(() =>
        {
            Assert.That(result, Is.Null);
            Assert.That(context.Items[CMSRouteTransformer.RefusedPageItemKey], Is.EqualTo(true));
        });
    }

    [Test]
    public async Task TransformAsync_APageThatIsNotThere_OrNoFilters_IsNotFound_Unmarked()
    {
        Match(ownedByThePage: true);
        var missing = Request();
        var unfiltered = Request();

        var first = await Transformer(_filters).TransformAsync(missing, new RouteValueDictionary());
        var second = await Transformer(null).TransformAsync(unfiltered, new RouteValueDictionary());

        Assert.Multiple(() =>
        {
            Assert.That(first, Is.Null);
            Assert.That(second, Is.Null);
            Assert.That(missing.Items.ContainsKey(CMSRouteTransformer.RefusedPageItemKey), Is.False);
            Assert.That(unfiltered.Items.ContainsKey(CMSRouteTransformer.RefusedPageItemKey), Is.False);
        });
    }
}
