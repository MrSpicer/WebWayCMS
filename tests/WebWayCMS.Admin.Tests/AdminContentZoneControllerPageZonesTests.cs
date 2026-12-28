using System.Security.Claims;

using WebWayCMS.Admin.Slots;
using Microsoft.AspNetCore.Mvc;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.ContentZones;
using WebWayCMS.Controllers.Admin;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.PageSets;
using WebWayCMS.Data.Services.Permissions;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Data.Services.Variants;
using WebWayCMS.Models.ContentZone;
using WebWayCMS.Services.Themes;
using Microsoft.AspNetCore.Http;

namespace WebWayCMS.Core.Tests;

[TestFixture]
public class AdminContentZoneControllerPageZonesTests
{
    private IContentZoneReader _model = null!;
    private IContentStore<PageDTO> _pageStore = null!;
    private IPageSetService _pageHistory = null!;
    private IContentStore<PageLayoutDTO> _layoutStore = null!;
    private ISiteService _sites = null!;
    private ISiteContext _siteContext = null!;
    private AdminContentZoneController _controller = null!;

    [SetUp]
    public void SetUp()
    {
        _model = Substitute.For<IContentZoneReader>();
        _pageStore = Substitute.For<IContentStore<PageDTO>>();
        _pageHistory = Substitute.For<IPageSetService>();
        _layoutStore = Substitute.For<IContentStore<PageLayoutDTO>>();
        _sites = Substitute.For<ISiteService>();
        _siteContext = Substitute.For<ISiteContext>();
        _controller = new AdminContentZoneController(_model, RegistrySubstitutes.Widgets(), _pageStore, _pageHistory,
            _layoutStore, _sites, _siteContext);
        new MvcHarness().Configure(_controller, new[] { "Admin" });
    }

    private static PageDTO Page(Guid nodeId, ContentVersionState state, string title = "About")
        => new()
        {
            Version = new ContentVersion { Node = new ContentNode { Id = nodeId }, Title = title, State = state }
        };

    [Test]
    public async Task PageZones_MissingPage_ReturnsNotFound()
    {
        _pageStore.GetCurrentDraftAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns((PageDTO?)null);

        Assert.That(await _controller.PageZones(Guid.NewGuid(), default), Is.InstanceOf<NotFoundResult>());
    }

    /// <summary>A controller whose write variant is <paramref name="variant"/>; the stores answer only in the default.</summary>
    private AdminContentZoneController InVariant(ContentVariant variant, ContentVariantScope scope)
    {
        _pageStore.GetCurrentDraftAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(_ => scope.Current == ContentVariant.Default ? Page(Guid.NewGuid(), ContentVersionState.Published, "Users") : null);
        _layoutStore.GetCurrentDraftAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(_ => scope.Current == ContentVariant.Default
                ? new PageLayoutDTO { Version = new ContentVersion { Title = "Wide" } }
                : null);
        var controller = new AdminContentZoneController(_model, RegistrySubstitutes.Widgets(), _pageStore, _pageHistory,
            _layoutStore, _sites, _siteContext, [], scope);
        new MvcHarness().Configure(controller, new[] { "Admin" });
        scope.Use(variant);
        return controller;
    }

    [Test]
    public async Task PageZones_PageNotTranslated_OffersToTranslateIt()
    {
        var pageId = Guid.NewGuid();
        var controller = InVariant(new ContentVariant("fr", string.Empty), new ContentVariantScope());

        var view = (ViewResult)await controller.PageZones(pageId, default);
        var model = (WebWayCMS.Admin.Partials.NotInVariantModel)view.Model!;

        Assert.Multiple(() =>
        {
            Assert.That(view.ViewName, Is.EqualTo("~/Views/AdminContentZone/NotInVariant.cshtml"));
            Assert.That(model, Is.EqualTo(new WebWayCMS.Admin.Partials.NotInVariantModel("pages", pageId, "Users", false, true, null)));
        });
    }

    [Test]
    public async Task LayoutZones_LayoutWithoutTheSegment_OffersToCreateIt()
    {
        var layoutId = Guid.NewGuid();
        var controller = InVariant(new ContentVariant(string.Empty, "visitor"), new ContentVariantScope());

        var view = (ViewResult)await controller.LayoutZones(layoutId, default);

        Assert.That(view.Model, Is.EqualTo(new WebWayCMS.Admin.Partials.NotInVariantModel(
            "pagelayouts", layoutId, "Wide", true, false, "visitor")));
    }

    [Test]
    public async Task PageZones_MissingInEveryVariant_ReturnsNotFound()
    {
        var scope = new ContentVariantScope();
        var controller = InVariant(new ContentVariant("fr", string.Empty), scope);
        _pageStore.GetCurrentDraftAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns((PageDTO?)null);

        Assert.That(await controller.PageZones(Guid.NewGuid(), default), Is.InstanceOf<NotFoundResult>());
    }

    [Test]
    public async Task PageZones_MissingInTheDefaultVariant_ReturnsNotFound()
    {
        var controller = InVariant(ContentVariant.Default, new ContentVariantScope());
        _pageStore.GetCurrentDraftAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns((PageDTO?)null);

        Assert.That(await controller.PageZones(Guid.NewGuid(), default), Is.InstanceOf<NotFoundResult>());
    }

    [Test]
    public async Task PageZones_PublishedPageWithZoneDrafts_ReadsDraftsAndReportsPending()
    {
        var pageId = Guid.NewGuid();
        var page = Page(pageId, ContentVersionState.Published);
        var slots = new List<PageZoneSlot> { new("Main", Guid.NewGuid()) };
        _pageStore.GetCurrentDraftAsync(pageId, Arg.Any<CancellationToken>()).Returns(page);
        _pageStore.GetAllVersionsAsync(pageId, Arg.Any<CancellationToken>()).Returns(new List<PageDTO> { page });
        _pageHistory.GetPagesWithUnpublishedChangesAsync(Arg.Any<IEnumerable<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(new HashSet<Guid> { pageId });
        _model.GetPageZoneSlotsAsync(pageId, Arg.Any<CancellationToken>()).Returns(slots);

        var view = (ViewResult)await _controller.PageZones(pageId, default);
        var vm = (PageZonesEditViewModel)view.Model!;

        Assert.Multiple(() =>
        {
            Assert.That(view.ViewName, Is.EqualTo("~/Views/AdminContentZone/PageZonesEdit.cshtml"));
            Assert.That(_controller.HttpContext.Items[WebWayCMS.PreviewConstants.DraftRequestItemKey], Is.EqualTo(true));
            Assert.That(vm.PageNodeId, Is.EqualTo(pageId));
            Assert.That(vm.PageTitle, Is.EqualTo("About"));
            Assert.That(vm.IsPublished, Is.True);
            Assert.That(vm.HasPendingChanges, Is.True);
            Assert.That(vm.HasPendingZoneChanges, Is.True);
            Assert.That(vm.Slots, Is.SameAs(slots));
        });
    }

    [Test]
    public async Task PageZones_IsPublishedOnlyInTheSelectedVariant()
    {
        var scope = new ContentVariantScope();
        var controller = new AdminContentZoneController(_model, RegistrySubstitutes.Widgets(), _pageStore, _pageHistory,
            _layoutStore, _sites, _siteContext, variantScope: scope);
        new MvcHarness().Configure(controller, new[] { "Admin" });
        var pageId = Guid.NewGuid();
        var englishLive = Page(pageId, ContentVersionState.Published);
        var frenchDraft = Page(pageId, ContentVersionState.Draft);
        frenchDraft.Version.Culture = "fr";
        _pageStore.GetCurrentDraftAsync(pageId, Arg.Any<CancellationToken>()).Returns(frenchDraft);
        _pageStore.GetAllVersionsAsync(pageId, Arg.Any<CancellationToken>())
            .Returns(new List<PageDTO> { frenchDraft, englishLive });
        _pageHistory.GetPagesWithUnpublishedChangesAsync(Arg.Any<IEnumerable<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(new HashSet<Guid>());

        PageZonesEditViewModel vm;
        using (scope.Use(new ContentVariant("fr", string.Empty)))
            vm = (PageZonesEditViewModel)((ViewResult)await controller.PageZones(pageId, default)).Model!;

        Assert.That(vm.IsPublished, Is.False);
    }

    [Test]
    public async Task PageZones_PassesTheUnplacedCandidates()
    {
        var pageId = Guid.NewGuid();
        var page = Page(pageId, ContentVersionState.Published);
        var candidates = new List<UnplacedZoneCandidate> { new(Guid.NewGuid(), Guid.NewGuid(), "Layout › Column3") };
        _pageStore.GetCurrentDraftAsync(pageId, Arg.Any<CancellationToken>()).Returns(page);
        _pageStore.GetAllVersionsAsync(pageId, Arg.Any<CancellationToken>()).Returns(new List<PageDTO> { page });
        _pageHistory.GetPagesWithUnpublishedChangesAsync(Arg.Any<IEnumerable<Guid>>(), Arg.Any<CancellationToken>()).Returns(new HashSet<Guid>());
        _model.GetUnplacedCandidatesAsync(pageId, Arg.Any<CancellationToken>()).Returns(candidates);

        var vm = (PageZonesEditViewModel)((ViewResult)await _controller.PageZones(pageId, default)).Model!;

        Assert.That(vm.UnplacedCandidates, Is.SameAs(candidates));
    }

    [Test]
    public async Task PageZones_UpToDateAndNeverPublished_Variants()
    {
        var liveId = Guid.NewGuid();
        var live = Page(liveId, ContentVersionState.Published);
        var newId = Guid.NewGuid();
        var draft = Page(newId, ContentVersionState.Draft);
        _pageStore.GetCurrentDraftAsync(liveId, Arg.Any<CancellationToken>()).Returns(live);
        _pageStore.GetAllVersionsAsync(liveId, Arg.Any<CancellationToken>()).Returns(new List<PageDTO> { live });
        _pageStore.GetCurrentDraftAsync(newId, Arg.Any<CancellationToken>()).Returns(draft);
        _pageStore.GetAllVersionsAsync(newId, Arg.Any<CancellationToken>()).Returns(new List<PageDTO> { draft });
        // The history service reports a page that is not live as having unpublished changes.
        _pageHistory.GetPagesWithUnpublishedChangesAsync(Arg.Any<IEnumerable<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(new HashSet<Guid> { newId });

        var upToDate = (PageZonesEditViewModel)((ViewResult)await _controller.PageZones(liveId, default)).Model!;
        var neverPublished = (PageZonesEditViewModel)((ViewResult)await _controller.PageZones(newId, default)).Model!;

        Assert.Multiple(() =>
        {
            Assert.That(upToDate.IsPublished, Is.True);
            Assert.That(upToDate.HasPendingChanges, Is.False);
            Assert.That(neverPublished.IsPublished, Is.False);
            Assert.That(neverPublished.HasPendingChanges, Is.True);
            Assert.That(neverPublished.HasPendingZoneChanges, Is.False);
        });
    }

    [Test]
    public async Task DiscardPageZones_RedirectsBackToTheEditor_ReportingFailures()
    {
        var pageId = Guid.NewGuid();
        _pageHistory.DiscardUnpublishedChangesAsync(pageId, Arg.Any<CancellationToken>()).Returns((true, (string?)null), (false, "boom"));

        var ok = (RedirectToActionResult)await _controller.DiscardPageZones(pageId, default);
        Assert.That(_controller.TempData.ContainsKey("Error"), Is.False);

        var failed = (RedirectToActionResult)await _controller.DiscardPageZones(pageId, default);

        Assert.Multiple(() =>
        {
            Assert.That(ok.ActionName, Is.EqualTo(nameof(AdminContentZoneController.PageZones)));
            Assert.That(ok.RouteValues!["pageNodeId"], Is.EqualTo(pageId));
            Assert.That(failed.ActionName, Is.EqualTo(nameof(AdminContentZoneController.PageZones)));
            Assert.That(_controller.TempData["Error"], Is.EqualTo("boom"));
        });
    }

    // ─── page layouts ─────────────────────────────────────────────────────────

    private static PageLayoutDTO Layout(Guid nodeId, ContentVersionState state, string title = "Default")
        => new()
        {
            ViewName = "_Layout",
            Version = new ContentVersion { Node = new ContentNode { Id = nodeId }, Title = title, State = state }
        };

    private void WirePage(PageDTO page)
    {
        var id = page.Version.Node.Id;
        _pageStore.GetCurrentDraftAsync(id, Arg.Any<CancellationToken>()).Returns(page);
        _pageStore.GetAllVersionsAsync(id, Arg.Any<CancellationToken>()).Returns(new List<PageDTO> { page });
        _pageHistory.GetPagesWithUnpublishedChangesAsync(Arg.Any<IEnumerable<Guid>>(), Arg.Any<CancellationToken>()).Returns(new HashSet<Guid>());
    }

    [Test]
    public async Task PageZones_LayoutLink_IsThePagesOwnChoice_ElseTheSiteDefault_ElseNone()
    {
        var chosen = Guid.NewGuid();
        var siteDefault = Guid.NewGuid();
        var siteId = Guid.NewGuid();
        var withChoice = Page(Guid.NewGuid(), ContentVersionState.Published);
        withChoice.Version.Relations.Add(new ContentRelation
        {
            Name = WebWayCMS.Services.Relations.ContentRelationRegistry.ConfigPrefix + "PageLayoutNodeId",
            TargetNodeId = chosen,
            Kind = RelationKind.Reference
        });
        var withoutChoice = Page(Guid.NewGuid(), ContentVersionState.Published);
        WirePage(withChoice);
        WirePage(withoutChoice);
        _siteContext.SiteId.Returns(siteId);
        _sites.GetAsync(siteId, Arg.Any<CancellationToken>()).Returns(new SiteInfo(siteId, "Site", true, [], siteDefault));

        var own = (PageZonesEditViewModel)((ViewResult)await _controller.PageZones(withChoice.Version.Node.Id, default)).Model!;
        var fallback = (PageZonesEditViewModel)((ViewResult)await _controller.PageZones(withoutChoice.Version.Node.Id, default)).Model!;
        _siteContext.SiteId.Returns((Guid?)null);
        var none = (PageZonesEditViewModel)((ViewResult)await _controller.PageZones(withoutChoice.Version.Node.Id, default)).Model!;

        Assert.Multiple(() =>
        {
            Assert.That(own.LayoutNodeId, Is.EqualTo(chosen));
            Assert.That(own.ContentType, Is.EqualTo("pages"));
            Assert.That(fallback.LayoutNodeId, Is.EqualTo(siteDefault));
            Assert.That(none.LayoutNodeId, Is.Null);
        });
    }

    [Test]
    public async Task LayoutZones_MissingLayout_ReturnsNotFound()
    {
        Assert.That(await _controller.LayoutZones(Guid.NewGuid(), default), Is.InstanceOf<NotFoundResult>());
    }

    [Test]
    public async Task LayoutZones_RendersTheLayoutsZonesInTheSameEditor()
    {
        var layoutId = Guid.NewGuid();
        var layout = Layout(layoutId, ContentVersionState.Published, "Admin");
        var slots = new List<PageZoneSlot> { new("Footer", Guid.NewGuid()) };
        _layoutStore.GetCurrentDraftAsync(layoutId, Arg.Any<CancellationToken>()).Returns(layout);
        _layoutStore.GetAllVersionsAsync(layoutId, Arg.Any<CancellationToken>()).Returns(new List<PageLayoutDTO> { layout });
        _pageHistory.GetPagesWithUnpublishedChangesAsync(Arg.Any<IEnumerable<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(new HashSet<Guid> { layoutId });
        _model.GetPageZoneSlotsAsync(layoutId, Arg.Any<CancellationToken>()).Returns(slots);

        var view = (ViewResult)await _controller.LayoutZones(layoutId, default);
        var vm = (PageZonesEditViewModel)view.Model!;

        Assert.Multiple(() =>
        {
            Assert.That(view.ViewName, Is.EqualTo("~/Views/AdminContentZone/PageZonesEdit.cshtml"));
            Assert.That(_controller.HttpContext.Items[WebWayCMS.PreviewConstants.DraftRequestItemKey], Is.EqualTo(true));
            Assert.That(vm.PageNodeId, Is.EqualTo(layoutId));
            Assert.That(vm.PageTitle, Is.EqualTo("Admin"));
            Assert.That(vm.ContentType, Is.EqualTo("pagelayouts"));
            Assert.That(vm.IsLayout, Is.True);
            Assert.That(vm.LayoutNodeId, Is.Null);
            Assert.That(vm.IsPublished, Is.True);
            Assert.That(vm.HasPendingChanges, Is.True);
            Assert.That(vm.Slots, Is.SameAs(slots));
        });
    }

    [Test]
    public async Task DiscardLayoutZones_RedirectsBackToTheLayoutEditor_ReportingFailures()
    {
        var layoutId = Guid.NewGuid();
        _pageHistory.DiscardUnpublishedChangesAsync(layoutId, Arg.Any<CancellationToken>()).Returns((true, (string?)null), (false, "boom"));

        var ok = (RedirectToActionResult)await _controller.DiscardLayoutZones(layoutId, default);
        Assert.That(_controller.TempData.ContainsKey("Error"), Is.False);
        var failed = (RedirectToActionResult)await _controller.DiscardLayoutZones(layoutId, default);

        Assert.Multiple(() =>
        {
            Assert.That(ok.ActionName, Is.EqualTo(nameof(AdminContentZoneController.LayoutZones)));
            Assert.That(ok.RouteValues!["layoutNodeId"], Is.EqualTo(layoutId));
            Assert.That(failed.ActionName, Is.EqualTo(nameof(AdminContentZoneController.LayoutZones)));
            Assert.That(_controller.TempData["Error"], Is.EqualTo("boom"));
        });
    }

    [Test]
    public async Task DiscardPageZones_KeepsTheSegmentAndThePostedCultureOnTheRedirect()
    {
        _siteContext.Cultures.Returns([new SiteCultureInfo("en-us", true, 0), new SiteCultureInfo("fr-ca", false, 1)]);
        var controller = InVariant(new ContentVariant("fr-ca", "visitor"), new ContentVariantScope());
        controller.HttpContext.Request.QueryString = new QueryString("?culture=fr-ca");

        var result = (RedirectToActionResult)await controller.DiscardPageZones(Guid.NewGuid(), default);

        Assert.Multiple(() =>
        {
            Assert.That(result.RouteValues!["segment"], Is.EqualTo("visitor"));
            Assert.That(result.RouteValues!["culture"], Is.EqualTo("fr-ca"));
        });
    }

    [Test]
    public async Task PageZones_SetsThePagesTheme_AndAffectsOnlyTheZones()
    {
        var pageId = Guid.NewGuid();
        var page = Page(pageId, ContentVersionState.Published);
        _pageStore.GetCurrentDraftAsync(pageId, Arg.Any<CancellationToken>()).Returns(page);
        _pageStore.GetAllVersionsAsync(pageId, Arg.Any<CancellationToken>()).Returns(new List<PageDTO> { page });
        _pageHistory.GetPagesWithUnpublishedChangesAsync(Arg.Any<IEnumerable<Guid>>(), Arg.Any<CancellationToken>()).Returns(new HashSet<Guid>());
        var themes = Substitute.For<IPageThemeResolver>();
        themes.ResolvePageThemeAsync(pageId, false, Arg.Any<CancellationToken>()).Returns("Acme");
        var controller = new AdminContentZoneController(_model, RegistrySubstitutes.Widgets(), _pageStore, _pageHistory,
            _layoutStore, _sites, _siteContext, pageThemes: themes);
        new MvcHarness().Configure(controller, new[] { "Admin" });

        var vm = (PageZonesEditViewModel)((ViewResult)await controller.PageZones(pageId, default)).Model!;

        Assert.That(vm.Theme, Is.EqualTo("Acme"));
    }

    [Test]
    public async Task LayoutZones_UsesThePublicTheme()
    {
        var layoutId = Guid.NewGuid();
        var layout = Layout(layoutId, ContentVersionState.Published);
        _layoutStore.GetCurrentDraftAsync(layoutId, Arg.Any<CancellationToken>()).Returns(layout);
        _layoutStore.GetAllVersionsAsync(layoutId, Arg.Any<CancellationToken>()).Returns(new List<PageLayoutDTO> { layout });
        _pageHistory.GetPagesWithUnpublishedChangesAsync(Arg.Any<IEnumerable<Guid>>(), Arg.Any<CancellationToken>()).Returns(new HashSet<Guid>());
        var themes = Substitute.For<IPageThemeResolver>();
        themes.ResolvePageThemeAsync(layoutId, true, Arg.Any<CancellationToken>()).Returns("PublicTheme");
        var controller = new AdminContentZoneController(_model, RegistrySubstitutes.Widgets(), _pageStore, _pageHistory,
            _layoutStore, _sites, _siteContext, pageThemes: themes);
        new MvcHarness().Configure(controller, new[] { "Admin" });

        var vm = (PageZonesEditViewModel)((ViewResult)await controller.LayoutZones(layoutId, default)).Model!;

        Assert.That(vm.Theme, Is.EqualTo("PublicTheme"));
    }

    [Test]
    public async Task ZoneEdit_UsesTheZonesPageTheme()
    {
        var zoneId = Guid.NewGuid();
        var pageId = Guid.NewGuid();
        _model.GetViewModelByIdAsync(zoneId, Arg.Any<CancellationToken>()).Returns(new ContentZoneViewModel { Id = zoneId });
        _model.GetParentPageNodeForZoneAsync(zoneId, Arg.Any<CancellationToken>()).Returns(pageId);
        var themes = Substitute.For<IPageThemeResolver>();
        themes.ResolvePageThemeAsync(pageId, false, Arg.Any<CancellationToken>()).Returns("Acme");
        var controller = new AdminContentZoneController(_model, RegistrySubstitutes.Widgets(), _pageStore, _pageHistory,
            _layoutStore, _sites, _siteContext, pageThemes: themes);
        new MvcHarness().Configure(controller, new[] { "Admin" });

        var vm = (ContentZoneViewModel)((ViewResult)await controller.ZoneEdit(zoneId, default)).Model!;

        Assert.That(vm.Theme, Is.EqualTo("Acme"));
    }

    [Test]
    public async Task Editors_OfAPageLayoutOrZoneTheUserMayNotView_AreNotFound_AndTellNoOne()
    {
        var (page, layout, zone, loose) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        _pageStore.GetCurrentDraftAsync(page, Arg.Any<CancellationToken>()).Returns(Page(page, ContentVersionState.Draft));
        _pageStore.GetAllVersionsAsync(page, Arg.Any<CancellationToken>()).Returns([]);
        _pageHistory.GetPagesWithUnpublishedChangesAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>()).Returns(new HashSet<Guid>());
        _model.GetParentPageNodeForZoneAsync(zone, Arg.Any<CancellationToken>()).Returns(page);
        _model.GetViewModelByIdAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(new ContentZoneViewModel());
        var items = Substitute.For<IItemPermissions>();
        var observer = Substitute.For<IAdminScreenObserver>();
        var controller = new AdminContentZoneController(_model, RegistrySubstitutes.Widgets(), _pageStore, _pageHistory,
            _layoutStore, _sites, _siteContext, [observer], items: items);
        new MvcHarness().Configure(controller, ["Editor"]);

        Assert.Multiple(async () =>
        {
            Assert.That(await controller.PageZones(page, default), Is.InstanceOf<NotFoundResult>());
            Assert.That(await controller.LayoutZones(layout, default), Is.InstanceOf<NotFoundResult>());
            Assert.That(await controller.ZoneEdit(zone, default), Is.InstanceOf<NotFoundResult>());
            Assert.That(await controller.ZoneEdit(loose, default), Is.InstanceOf<NotFoundResult>());
        });
        await observer.DidNotReceiveWithAnyArgs().OpeningAsync(default!, default!, default);

        items.AllowsAsync(Arg.Any<ClaimsPrincipal?>(), ContentPermissions.View, page, null, Arg.Any<CancellationToken>()).Returns(true);
        Assert.That(await controller.ZoneEdit(zone, default), Is.InstanceOf<ViewResult>(), "a zone follows its page");
        Assert.That(await controller.PageZones(page, default), Is.InstanceOf<ViewResult>());
    }
}
