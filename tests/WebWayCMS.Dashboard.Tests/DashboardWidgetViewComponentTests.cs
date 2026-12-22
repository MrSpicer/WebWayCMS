using System.Security.Claims;

using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewComponents;
using Microsoft.Extensions.DependencyInjection;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Attributes;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.ContentTypes;
using WebWayCMS.Data.Services.Permissions;
using WebWayCMS.Models.Dashboard;
using WebWayCMS.Tests.Shared;
using WebWayCMS.ViewComponents;

namespace WebWayCMS.Presentation.Tests;

[TestFixture]
public class DashboardWidgetViewComponentTests
{
    private static readonly DashboardQuickActions QuickActions = new([new DashboardLink("New Page", "/wadmin/pages/create", "fas fa-plus")], []);
    private static readonly DashboardRecentChanges RecentChanges = new([], null);
    private static readonly IReadOnlyList<DashboardContentTypeCard> ContentTypes =
        [new DashboardContentTypeCard("pages", "Pages", "fas fa-file", "/wadmin/pages", ContentTypeCounts.Empty)];
    private static readonly IReadOnlyList<DashboardContentTypeCard> SystemTypes =
        [new DashboardContentTypeCard("widgets", "Widgets", "fas fa-cube", "/wadmin/widgets", ContentTypeCounts.Empty)];
    private static readonly IReadOnlyList<DashboardRecentItem> AwaitingReview = [];
    private static readonly DashboardSiteSummary Site = new(3, new DashboardUserSummary(1, 0, 0), new MediaLibrarySummary(0, 0), null);

    private IDashboardModel _dashboard = null!;

    [SetUp]
    public void SetUp()
    {
        _dashboard = Substitute.For<IDashboardModel>();
        _dashboard.GetQuickActionsAsync(Arg.Any<CancellationToken>()).Returns(QuickActions);
        _dashboard.GetRecentChangesAsync(Arg.Any<bool>(), Arg.Any<CancellationToken>()).Returns(RecentChanges);
        _dashboard.GetContentTypesAsync(Arg.Any<CancellationToken>()).Returns(ContentTypes);
        _dashboard.GetSystemTypesAsync(Arg.Any<CancellationToken>()).Returns(SystemTypes);
        _dashboard.GetSiteSummaryAsync(Arg.Any<CancellationToken>()).Returns(Site);
        _dashboard.GetAwaitingReviewAsync(Arg.Any<CancellationToken>()).Returns(AwaitingReview);
    }

    public static IEnumerable<TestCaseData> Widgets()
    {
        yield return new TestCaseData(new DashboardQuickActionsViewComponent(), "DashboardQuickActions", QuickActions).SetName("QuickActions");
        yield return new TestCaseData(new DashboardRecentChangesViewComponent(), "DashboardRecentChanges", RecentChanges).SetName("RecentChanges");
        yield return new TestCaseData(new DashboardContentTypesViewComponent(), "DashboardContentTypes", ContentTypes).SetName("ContentTypes");
        yield return new TestCaseData(new DashboardSystemTypesViewComponent(), "DashboardSystemTypes", SystemTypes).SetName("SystemTypes");
        yield return new TestCaseData(new DashboardSiteSummaryViewComponent(), "DashboardSiteSummary", Site).SetName("SiteSummary");
        yield return new TestCaseData(new DashboardAwaitingReviewViewComponent(), "DashboardAwaitingReview", AwaitingReview).SetName("AwaitingReview");
    }

    private void Attach(ViewComponent component, string name, string path = "/wadmin", string role = "Admin", bool withModel = true)
    {
        var widget = WidgetComponentHarness.Attach(component, services =>
        {
            services.AddSingleton<IPermissionService>(new RolePermissions());
            if (withModel)
                services.AddSingleton(_dashboard);
        });
        widget.Hit(name, WidgetRenderMode.Admin, "default", "admin.default");
        widget.Hit(name, WidgetRenderMode.Edit, "default", "edit.default");
        component.HttpContext.Request.Path = path;
        component.HttpContext.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Role, role)], "Test"));
    }

    [TestCaseSource(nameof(Widgets))]
    public async Task AdminPage_RendersItsSection(DashboardWidgetViewComponent component, string name, object expected)
    {
        Attach(component, name);

        var result = await component.InvokeAsync();

        Assert.Multiple(() =>
        {
            Assert.That(ViewComponentHarness.ViewName(result), Is.EqualTo("admin.default"));
            Assert.That(ViewComponentHarness.Model(result), Is.SameAs(expected));
        });
    }

    [TestCaseSource(nameof(Widgets))]
    public async Task EditMode_RendersTheCardWithoutLoading(DashboardWidgetViewComponent component, string name, object _)
    {
        Attach(component, name);
        component.ViewComponentContext.ViewData["ContentZone:RenderMode"] = WidgetRenderMode.Edit;

        var result = await component.InvokeAsync();

        Assert.Multiple(() =>
        {
            Assert.That(ViewComponentHarness.ViewName(result), Is.EqualTo("edit.default"));
            Assert.That(ViewComponentHarness.Model(result), Is.Null);
        });
        Assert.That(_dashboard.ReceivedCalls(), Is.Empty);
    }

    [Test]
    public async Task RecentChanges_ConfigurationChoosesEveryLanguageOrTheSelectedCulture()
    {
        var component = new DashboardRecentChangesViewComponent();
        Attach(component, "DashboardRecentChanges");

        await component.InvokeAsync(new DashboardRecentChangesConfiguration { IncludeEveryLanguage = true });
        await component.InvokeAsync(new DashboardRecentChangesConfiguration { IncludeEveryLanguage = false });
        // An empty stored configuration (or none at all) keeps the default: the selected culture only.
        await component.InvokeAsync(new DashboardRecentChangesConfiguration());
        await component.InvokeAsync(new { });

        Assert.Multiple(async () =>
        {
            Assert.That(_dashboard.ReceivedCalls().Count(c => c.GetMethodInfo().Name == nameof(IDashboardModel.GetRecentChangesAsync)), Is.EqualTo(4));
            await _dashboard.Received(1).GetRecentChangesAsync(true, Arg.Any<CancellationToken>());
            await _dashboard.Received(3).GetRecentChangesAsync(false, Arg.Any<CancellationToken>());
        });
    }

    [Test]
    public async Task PublicPage_RendersNothing()
    {
        var component = new DashboardContentTypesViewComponent();
        Attach(component, "DashboardContentTypes", path: "/about");

        var result = await component.InvokeAsync();

        Assert.That(result, Is.InstanceOf<ContentViewComponentResult>());
        Assert.That(_dashboard.ReceivedCalls(), Is.Empty);
    }

    [Test]
    public async Task NonAdmin_RendersNothing()
    {
        var component = new DashboardContentTypesViewComponent();
        Attach(component, "DashboardContentTypes", role: "Editor");

        var result = await component.InvokeAsync();

        Assert.That(result, Is.InstanceOf<ContentViewComponentResult>());
        Assert.That(_dashboard.ReceivedCalls(), Is.Empty);
    }

    [Test]
    public async Task NoDashboardModel_RenderingOnlyHost_RendersNothing()
    {
        var component = new DashboardSiteSummaryViewComponent();
        Attach(component, "DashboardSiteSummary", withModel: false);

        var result = await component.InvokeAsync();

        Assert.That(result, Is.InstanceOf<ContentViewComponentResult>());
    }
}
