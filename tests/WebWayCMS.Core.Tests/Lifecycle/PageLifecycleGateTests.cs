using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.Lifecycle;
using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Models.Page;
using WebWayCMS.Models.PageHistory;
using WebWayCMS.Models.PageLayout;
using WebWayCMS.Models.Shared;
using WebWayCMS.Pages;
using WebWayCMS.Services;

namespace WebWayCMS.Core.Tests.Lifecycle;

/// <summary>
/// A page's or page layout's own publish entry points (the toolbar, the seeder's zone publish) run through the
/// lifecycle gate as a publish of the root; a denial touches nothing.
/// </summary>
[TestFixture]
public class PageLifecycleGateTests
{
    private const string Denied = "Not yours.";

    private CapturingContentLifecycle _lifecycle = null!;
    private IContentZoneService _zones = null!;
    private IContentStore<PageDTO> _pages = null!;
    private IContentStore<PageLayoutDTO> _layouts = null!;

    [SetUp]
    public void SetUp()
    {
        _lifecycle = new CapturingContentLifecycle { DenyReason = Denied };
        _zones = Substitute.For<IContentZoneService>();
        _pages = Substitute.For<IContentStore<PageDTO>>();
        _layouts = Substitute.For<IContentStore<PageLayoutDTO>>();
    }

    private AdminCrudServices Services()
        => new(Substitute.For<IChangeSetScope>(), TestSupport.AcceptingBinder(), TestSupport.PassThroughDeletes(), _lifecycle);

    private PageModel Page() => new(
        _pages, TestSupport.CreateMapper(), Substitute.For<IPageControllerRegistry>(), Substitute.For<IViewDiscoveryService>(),
        Substitute.For<IRouteRegistrationService>(), Substitute.For<ICMSRouteService>(), _zones,
        Substitute.For<IPageHistoryService>(), Substitute.For<IContentStore<RouteDTO>>(), Substitute.For<ICmsTransaction>(),
        Substitute.For<ICMSRouteRegistry>(), Services());

    private PageLayoutModel Layout() => new(
        _layouts, TestSupport.CreateMapper(), _zones, Substitute.For<IPageHistoryService>(),
        Substitute.For<ISiteService>(), Substitute.For<ISiteContext>(), Services());

    [Test]
    public async Task PageEntryPoints_AreGatedAsThePagesPublishOrUnpublish()
    {
        var node = Guid.NewGuid();
        var page = Page();

        var published = await page.PublishPageAsync(node);
        var unpublished = await page.UnpublishPageAsync(node);
        var zoneItems = await page.PublishZoneItemsAsync(node, [Guid.NewGuid()]);

        Assert.Multiple(() =>
        {
            Assert.That(published, Is.EqualTo((false, (string?)Denied, 0)));
            Assert.That(unpublished, Is.EqualTo((false, (string?)Denied)));
            Assert.That(zoneItems.Errors, Is.EqualTo(new[] { Denied }));
            Assert.That(_lifecycle.Runs, Is.EqualTo(new[]
            {
                new ContentOperation(ContentLifecycleAction.Publish, "pages", node),
                new ContentOperation(ContentLifecycleAction.Unpublish, "pages", node),
                new ContentOperation(ContentLifecycleAction.Publish, "pages", node)
            }));
        });
        await _pages.DidNotReceiveWithAnyArgs().PublishAsync(default);
        await _zones.DidNotReceiveWithAnyArgs().PublishPageZoneItemsAsync(default, default!);
    }

    [Test]
    public async Task LayoutEntryPoints_AreGatedAsTheLayoutsPublish()
    {
        var node = Guid.NewGuid();
        var layout = Layout();

        var published = await layout.PublishLayoutAsync(node);
        var zoneItems = await layout.PublishZoneItemsAsync(node, [Guid.NewGuid()]);

        Assert.Multiple(() =>
        {
            Assert.That(published, Is.EqualTo((false, (string?)Denied)));
            Assert.That(zoneItems.Errors, Is.EqualTo(new[] { Denied }));
            Assert.That(_lifecycle.Runs, Is.All.EqualTo(new ContentOperation(ContentLifecycleAction.Publish, "pagelayouts", node)));
        });
        await _layouts.DidNotReceiveWithAnyArgs().PublishAsync(default);
    }
}
