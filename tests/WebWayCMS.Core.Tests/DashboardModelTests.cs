using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Controllers.Admin.Handlers;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.ContentTypes;
using WebWayCMS.Data.Services.Users;
using WebWayCMS.Models.Dashboard;

namespace WebWayCMS.Core.Tests;

[TestFixture]
public class DashboardModelTests
{
    private IContentTypeRegistry _contentTypes = null!;
    private IContentTypeRegistrationService _registrations = null!;
    private IAdminHandlerRegistry _handlers = null!;
    private IContentOverviewService _overview = null!;
    private ICMSRouteService _routes = null!;
    private IUserAdminService _users = null!;
    private IMediaLibrary _media = null!;

    [SetUp]
    public void SetUp()
    {
        _contentTypes = Substitute.For<IContentTypeRegistry>();
        _registrations = Substitute.For<IContentTypeRegistrationService>();
        _handlers = Substitute.For<IAdminHandlerRegistry>();
        _overview = Substitute.For<IContentOverviewService>();
        _routes = Substitute.For<ICMSRouteService>();
        _users = Substitute.For<IUserAdminService>();
        _media = Substitute.For<IMediaLibrary>();

        _registrations.GetPublishedByKeyAsync(Arg.Any<CancellationToken>())
            .Returns(new Dictionary<string, ContentTypeRegistrationDTO>(StringComparer.OrdinalIgnoreCase));
        _overview.GetCountsByTypeAsync(Arg.Any<CancellationToken>())
            .Returns(new Dictionary<string, ContentTypeCounts>(StringComparer.OrdinalIgnoreCase));
        _overview.GetRecentlyChangedAsync(Arg.Any<IReadOnlyCollection<string>>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(new List<RecentContentItem>());
        _routes.GetActiveRoutesAsync(Arg.Any<CancellationToken>()).Returns(new List<CMSRouteDTO>());
        _users.ListAsync(Arg.Any<UserListQuery>(), Arg.Any<CancellationToken>()).Returns(new UserListPage([], 0, 0, 1));
        _media.GetSummaryAsync(Arg.Any<CancellationToken>()).Returns(new MediaLibrarySummary(0, 0));
        _handlers.All.Returns(new List<IAdminCrudHandler>());
        // NSubstitute would otherwise hand back an auto-substituted handler for every key.
        _handlers.GetHandler(Arg.Any<string>()).Returns((IAdminCrudHandler?)null);
    }

    private DashboardModel Model() => new(_contentTypes, _registrations, _handlers, _overview, _routes, _users, _media);

    private static IAdminCrudHandler Handler(string key, string displayName, bool isContentType = true)
    {
        var handler = Substitute.For<IAdminCrudHandler>();
        handler.ContentType.Returns(key);
        handler.DisplayName.Returns(displayName);
        handler.IsContentType.Returns(isContentType);
        return handler;
    }

    private void Handlers(params IAdminCrudHandler[] handlers)
    {
        _handlers.All.Returns(handlers.ToList());
        foreach (var handler in handlers)
        {
            var key = handler.ContentType;
            _handlers.GetHandler(key).Returns(handler);
        }
    }

    private void Registrations(params ContentTypeRegistrationDTO[] registrations)
        => _registrations.GetPublishedByKeyAsync(Arg.Any<CancellationToken>())
            .Returns(registrations.ToDictionary(r => r.ContentTypeKey, StringComparer.OrdinalIgnoreCase));

    private static ContentTypeRegistrationDTO Registration(
        string key, string displayName = "", string plural = "", string icon = "", int order = 0)
        => new() { ContentTypeKey = key, DisplayName = displayName, PluralDisplayName = plural, IconClass = icon, Order = order };

    [Test]
    public void Constructor_NullArguments_Throw()
    {
        Assert.Multiple(() =>
        {
            Assert.That(() => new DashboardModel(null!, _registrations, _handlers, _overview, _routes, _users, _media), Throws.ArgumentNullException);
            Assert.That(() => new DashboardModel(_contentTypes, null!, _handlers, _overview, _routes, _users, _media), Throws.ArgumentNullException);
            Assert.That(() => new DashboardModel(_contentTypes, _registrations, null!, _overview, _routes, _users, _media), Throws.ArgumentNullException);
            Assert.That(() => new DashboardModel(_contentTypes, _registrations, _handlers, null!, _routes, _users, _media), Throws.ArgumentNullException);
            Assert.That(() => new DashboardModel(_contentTypes, _registrations, _handlers, _overview, null!, _users, _media), Throws.ArgumentNullException);
            Assert.That(() => new DashboardModel(_contentTypes, _registrations, _handlers, _overview, _routes, null!, _media), Throws.ArgumentNullException);
            Assert.That(() => new DashboardModel(_contentTypes, _registrations, _handlers, _overview, _routes, _users, null!), Throws.ArgumentNullException);
        });
    }

    [Test]
    public async Task SectionMethods_SplitNamesOrderAndLinkEveryRegisteredType()
    {
        _contentTypes.All.Returns(new List<ContentTypeDescriptor>
        {
            new("pages", typeof(PageDTO), "Page", "Pages"),
            new("articles", typeof(ArticleDTO)),
            new("widgets", typeof(WidgetRegistrationDTO), "Widget", "Widgets"),
            new("images", typeof(ImageDTO), "Image", "Images"),
            new("storeonly", typeof(ContentBlockDTO)),
        });
        Handlers(
            Handler("pages", "Page"),
            Handler("articles", "Article"),
            Handler("widgets", "Widget"),
            Handler("images", "Image"),
            Handler("cmsroutes", "CMS Route", isContentType: false));
        Registrations(
            Registration("pages", "Web Page", "Web Pages", "fas fa-file", order: 2),
            Registration("articles", order: 1),
            Registration("widgets", "Widget", "Widgets", order: 0));
        _overview.GetCountsByTypeAsync(Arg.Any<CancellationToken>())
            .Returns(new Dictionary<string, ContentTypeCounts>(StringComparer.OrdinalIgnoreCase)
            {
                ["pages"] = new(3, 2, 1),
            });
        var model = Model();

        var contentTypes = await model.GetContentTypesAsync();
        var systemTypes = await model.GetSystemTypesAsync();
        var quickActions = await model.GetQuickActionsAsync();
        var site = await model.GetSiteSummaryAsync();

        Assert.Multiple(() =>
        {
            Assert.That(contentTypes, Is.EqualTo(new[]
            {
                new DashboardContentTypeCard("articles", "Articles", DashboardModel.DefaultIconClass, "/wadmin/articles", ContentTypeCounts.Empty),
                new DashboardContentTypeCard("pages", "Web Pages", "fas fa-file", "/wadmin/pages", new ContentTypeCounts(3, 2, 1)),
            }));
            Assert.That(systemTypes.Select(t => (t.Key, t.Name, t.Href)), Is.EqualTo(new[]
            {
                ("widgets", "Widgets", (string?)"/wadmin/widgets"),
                ("storeonly", "Content Blocks", null),
                ("images", "Images", "/wadmin/images"),
            }));
            Assert.That(quickActions.CreateLinks, Is.EqualTo(new[]
            {
                new DashboardLink("New Article", "/wadmin/articles/create", "fas fa-plus"),
                new DashboardLink("New Web Page", "/wadmin/pages/create", "fas fa-plus"),
            }));
            Assert.That(quickActions.ManageLinks.Select(l => (l.Name, l.Href, l.IconClass)), Is.EqualTo(new[]
            {
                ("Articles", "/wadmin/articles", DashboardModel.DefaultIconClass),
                ("Web Pages", "/wadmin/pages", "fas fa-file"),
            }));
            Assert.That(site.MediaHref, Is.EqualTo("/wadmin/images"));
        });
    }

    [Test]
    public async Task GetRecentChangesAsync_CoversTheContentSectionAndLinksToTheEditor()
    {
        var nodeId = Guid.NewGuid();
        var changed = new DateTime(2026, 5, 1, 0, 0, 0, DateTimeKind.Utc);
        _contentTypes.All.Returns(new List<ContentTypeDescriptor>
        {
            new("pages", typeof(PageDTO), "Page", "Pages"),
            new("widgets", typeof(WidgetRegistrationDTO), "Widget", "Widgets"),
        });
        Handlers(Handler("pages", "Page"), Handler("widgets", "Widget"));
        Registrations(Registration("pages", "Page", "Pages"), Registration("widgets", "Widget", "Widgets"));
        _overview.GetRecentlyChangedAsync(
                Arg.Is<IReadOnlyCollection<string>>(k => k.SequenceEqual(new[] { "pages" })), DashboardModel.RecentCount, Arg.Any<CancellationToken>())
            .Returns(new List<RecentContentItem>
            {
                new(nodeId, "Pages", "About", "Edited", ContentVersionState.Draft, changed, true),
            });

        var recent = await Model().GetRecentChangesAsync();

        Assert.Multiple(() =>
        {
            Assert.That(recent.Items, Is.EqualTo(new[]
            {
                new DashboardRecentItem("About", "Page", "Edited", ContentVersionState.Draft, changed, true, $"/wadmin/pages/edit/{nodeId}"),
            }));
            Assert.That(recent.FirstCreateLink, Is.EqualTo(new DashboardLink("New Page", "/wadmin/pages/create", "fas fa-plus")));
        });
    }

    [Test]
    public async Task SectionMethods_SummariseRoutesUsersAndMedia_WithNoTypes()
    {
        _contentTypes.All.Returns(new List<ContentTypeDescriptor>());
        _routes.GetActiveRoutesAsync(Arg.Any<CancellationToken>()).Returns(new List<CMSRouteDTO> { new(), new() });
        _users.ListAsync(Arg.Is<UserListQuery>(q => q.Status == UserStatus.Active && q.Take == 1), Arg.Any<CancellationToken>())
            .Returns(new UserListPage([], 4, 0, 1));
        _users.ListAsync(Arg.Is<UserListQuery>(q => q.Status == UserStatus.Unconfirmed), Arg.Any<CancellationToken>())
            .Returns(new UserListPage([], 2, 0, 1));
        _users.ListAsync(Arg.Is<UserListQuery>(q => q.Status == UserStatus.Locked), Arg.Any<CancellationToken>())
            .Returns(new UserListPage([], 1, 0, 1));
        _media.GetSummaryAsync(Arg.Any<CancellationToken>()).Returns(new MediaLibrarySummary(3, 2048));

        var model = Model();

        var site = await model.GetSiteSummaryAsync();
        var contentTypes = await model.GetContentTypesAsync();
        var recent = await model.GetRecentChangesAsync();

        Assert.Multiple(() =>
        {
            Assert.That(site.ActiveRouteCount, Is.EqualTo(2));
            Assert.That(site.Users, Is.EqualTo(new DashboardUserSummary(4, 2, 1)));
            Assert.That(site.Users.Total, Is.EqualTo(7));
            Assert.That(site.Media, Is.EqualTo(new MediaLibrarySummary(3, 2048)));
            Assert.That(site.MediaHref, Is.Null);
            Assert.That(contentTypes, Is.Empty);
            Assert.That(recent.Items, Is.Empty);
            Assert.That(recent.FirstCreateLink, Is.Null);
        });
    }

    [Test]
    public async Task SectionMethods_ReadRegistrationsAndCountsOncePerModel()
    {
        _contentTypes.All.Returns(new List<ContentTypeDescriptor> { new("pages", typeof(PageDTO), "Page", "Pages") });
        Handlers(Handler("pages", "Page"));
        Registrations(Registration("pages", "Page", "Pages"));
        var model = Model();

        await model.GetQuickActionsAsync();
        await model.GetRecentChangesAsync();
        await model.GetContentTypesAsync();
        await model.GetSystemTypesAsync();
        await model.GetSiteSummaryAsync();

        await _registrations.Received(1).GetPublishedByKeyAsync(Arg.Any<CancellationToken>());
        await _overview.Received(1).GetCountsByTypeAsync(Arg.Any<CancellationToken>());
    }
}
