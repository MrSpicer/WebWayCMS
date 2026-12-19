using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Controllers.Admin.Handlers;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.ContentTypes;
using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Data.Services.Users;
using WebWayCMS.Models.Dashboard;

namespace WebWayCMS.Core.Tests;

/// <summary>The Site section's heading: the current site's name, when the model can know it.</summary>
[TestFixture]
public class DashboardModelSiteNameTests
{
    private static readonly Guid Site = Guid.NewGuid();

    private ISiteService _sites = null!;
    private ISiteContext _siteContext = null!;

    [SetUp]
    public void SetUp()
    {
        _sites = Substitute.For<ISiteService>();
        _siteContext = Substitute.For<ISiteContext>();
        _siteContext.SiteId.Returns(Site);
        _sites.GetAsync(Site, Arg.Any<CancellationToken>()).Returns(new SiteInfo(Site, "Main site", true, []));
    }

    private static DashboardModel Model(ISiteService? sites, ISiteContext? siteContext)
    {
        var registrations = Substitute.For<IContentTypeRegistrationService>();
        registrations.GetPublishedByKeyAsync(Arg.Any<CancellationToken>())
            .Returns(new Dictionary<string, ContentTypeRegistrationDTO>(StringComparer.OrdinalIgnoreCase));
        var overview = Substitute.For<IContentOverviewService>();
        overview.GetCountsByTypeAsync(Arg.Any<CancellationToken>())
            .Returns(new Dictionary<string, ContentTypeCounts>(StringComparer.OrdinalIgnoreCase));
        var routes = Substitute.For<ICMSRouteService>();
        routes.GetActiveRoutesAsync(Arg.Any<CancellationToken>()).Returns(new List<CMSRouteDTO>());
        var users = Substitute.For<IUserAdminService>();
        users.ListAsync(Arg.Any<UserListQuery>(), Arg.Any<CancellationToken>()).Returns(new UserListPage([], 0, 0, 1));
        var media = Substitute.For<IMediaSummarySource>();
        media.GetSummaryAsync(Arg.Any<CancellationToken>()).Returns(new MediaLibrarySummary(0, 0));

        return new DashboardModel(Substitute.For<IContentTypeRegistry>(), registrations, Substitute.For<IAdminHandlerRegistry>(),
            overview, routes, users, media, sites, siteContext);
    }

    [Test]
    public async Task GetSiteSummaryAsync_CurrentSite_IsNamed()
        => Assert.That((await Model(_sites, _siteContext).GetSiteSummaryAsync()).SiteName, Is.EqualTo("Main site"));

    [Test]
    public async Task GetSiteSummaryAsync_CurrentSiteNotFound_HasNoName()
    {
        _sites.GetAsync(Site, Arg.Any<CancellationToken>()).Returns((SiteInfo?)null);

        Assert.That((await Model(_sites, _siteContext).GetSiteSummaryAsync()).SiteName, Is.Null);
    }

    [Test]
    public async Task GetSiteSummaryAsync_NoSiteYet_HasNoName()
    {
        _siteContext.SiteId.Returns((Guid?)null);

        Assert.That((await Model(_sites, _siteContext).GetSiteSummaryAsync()).SiteName, Is.Null);
    }

    [Test]
    public async Task GetSiteSummaryAsync_WithoutSiteServices_HasNoName()
    {
        Assert.Multiple(async () =>
        {
            Assert.That((await Model(null, _siteContext).GetSiteSummaryAsync()).SiteName, Is.Null);
            Assert.That((await Model(_sites, null).GetSiteSummaryAsync()).SiteName, Is.Null);
        });
    }
}
