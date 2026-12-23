using Microsoft.AspNetCore.Http;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Controllers.Admin.Handlers;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.Hooks;
using WebWayCMS.Data.Services.PageSets;
using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Data.Services.Variants;
using WebWayCMS.Mapping;
using WebWayCMS.Models.PageLayout;
using WebWayCMS.Models.Shared;
using WebWayCMS.Services.ContentWriting;
using WebWayCMS.Services.Themes;
using WebWayCMS.Services.Relations;

namespace WebWayCMS.Core.Tests.PageLayouts;

[TestFixture]
public class PageLayoutModelTests
{
    private static readonly Guid SiteId = Guid.NewGuid();

    private IContentStore<PageLayoutDTO> _store = null!;
    private IMapper _mapper = null!;
    private IContentZoneService _zones = null!;
    private IPageSetRecorder _history = null!;
    private IPageSetService _pageSets = null!;
    private IContentVersionDeletionHook _deletionHook = null!;
    private ISiteService _sites = null!;
    private ISiteContext _siteContext = null!;
    private IChangeSetScope _scope = null!;
    private PageLayoutModel _model = null!;

    [SetUp]
    public void SetUp()
    {
        _store = Substitute.For<IContentStore<PageLayoutDTO>>();
        _mapper = TestSupport.CreateMapper();
        _zones = Substitute.For<IContentZoneService>();
        _history = Substitute.For<IPageSetRecorder>();
        _pageSets = Substitute.For<IPageSetService>();
        _sites = Substitute.For<ISiteService>();
        _siteContext = Substitute.For<ISiteContext>();
        _siteContext.SiteId.Returns(SiteId);
        _scope = Substitute.For<IChangeSetScope>();
        _sites.GetSitesUsingDefaultPageLayoutAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(new List<Guid>());
        _deletionHook = Substitute.For<IContentVersionDeletionHook>();
        _deletionHook.RefuseAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns((string?)null);
        _model = NewModel();
    }

    private PageLayoutAdminHandler Admin => new(_model, _store, _pageSets, _sites, _siteContext);

    private PageLayoutModel NewModel()
        => new PageLayoutModel(_store, _mapper, _zones, _history, _sites, new ContentWriteServices(_scope, TestSupport.AcceptingBinder(), TestSupport.PassThroughDeletes(), hooks: new ContentStoreHooks([], [_deletionHook])));

    private static PageLayoutDTO Layout(string title, string viewName = "_Layout", Guid? nodeId = null)
    {
        var id = nodeId ?? Guid.NewGuid();
        return new PageLayoutDTO
        {
            VersionId = Guid.NewGuid(),
            ViewName = viewName,
            Version = new ContentVersion { NodeId = id, Node = new ContentNode { Id = id, CreatedUtc = DateTime.UtcNow }, Title = title }
        };
    }

    [Test]
    public void Constructor_NullArguments_Throw()
    {
        var binder = TestSupport.AcceptingBinder();
        var deletes = TestSupport.PassThroughDeletes();
        Assert.Multiple(() =>
        {
            Assert.That(() => new PageLayoutModel(null!, _mapper, _zones, _history, _sites, new ContentWriteServices(_scope, binder, deletes)), Throws.ArgumentNullException);
            Assert.That(() => new PageLayoutModel(_store, null!, _zones, _history, _sites, new ContentWriteServices(_scope, binder, deletes)), Throws.ArgumentNullException);
            Assert.That(() => new PageLayoutModel(_store, _mapper, null!, _history, _sites, new ContentWriteServices(_scope, binder, deletes)), Throws.ArgumentNullException);
            Assert.That(() => new PageLayoutModel(_store, _mapper, _zones, null!, _sites, new ContentWriteServices(_scope, binder, deletes)), Throws.ArgumentNullException);
            Assert.That(() => new PageLayoutModel(_store, _mapper, _zones, _history, null!, new ContentWriteServices(_scope, binder, deletes)), Throws.ArgumentNullException);
            Assert.That(() => new PageLayoutAdminHandler(_model, _store, _pageSets, _sites, null!), Throws.ArgumentNullException);
        });
    }

    [Test]
    public void Metadata_DescribesTheContentType()
    {
        Assert.Multiple(() =>
        {
            Assert.That(_model.ContentType, Is.EqualTo("pagelayouts"));
            Assert.That(_model.DisplayName, Is.EqualTo("Page Layout"));
            Assert.That(Admin.SupportsPreview, Is.True);
            Assert.That(Admin.IndexViewPath, Is.EqualTo("~/Views/AdminPageLayout/PageLayouts.cshtml"));
            Assert.That(Admin.UpsertViewPath, Is.EqualTo("~/Views/AdminPageLayout/PageLayoutUpsert.cshtml"));
            Assert.That(_model.CreateEmptyUpsertViewModel(), Is.InstanceOf<PageLayoutUpsertViewModel>());
        });
    }

    [Test]
    public async Task GetIndexViewModelAsync_ListsLayoutsByTitle_WithStatusAndTheSiteDefault()
    {
        var admin = Layout("admin", "_LayoutAdmin");
        var main = Layout("Default");
        var draft = Layout("Wide", "_LayoutWide");
        _store.StubCurrentDrafts(main, draft, admin);
        _store.GetPublishedNodeIdsAsync(Arg.Any<CancellationToken>()).Returns([main.Version.NodeId, admin.Version.NodeId]);
        _pageSets.GetPagesWithUnpublishedChangesAsync(Arg.Any<IEnumerable<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(new HashSet<Guid> { admin.Version.NodeId, draft.Version.NodeId });
        _sites.GetAsync(SiteId, Arg.Any<CancellationToken>()).Returns(new SiteInfo(SiteId, "Site", true, [], main.Version.NodeId));

        var vm = (PageLayoutIndexViewModel)await Admin.GetIndexViewModelAsync();

        var rows = vm.PageLayouts;
        Assert.Multiple(() =>
        {
            Assert.That(rows.Select(r => r.Title), Is.EqualTo(new[] { "admin", "Default", "Wide" }));
            Assert.That(rows.Select(r => r.IsPublished), Is.EqualTo(new[] { true, true, false }));
            Assert.That(rows.Select(r => r.HasPendingChanges), Is.EqualTo(new[] { true, false, false }), "pending only counts for live layouts");
            Assert.That(rows.Select(r => r.IsSiteDefault), Is.EqualTo(new[] { false, true, false }));
            Assert.That(rows[1].ViewName, Is.EqualTo("_Layout"));
        });
    }

    [Test]
    public async Task GetIndexViewModelAsync_NoSiteAndNullSets_StillLists()
    {
        _siteContext.SiteId.Returns((Guid?)null);
        var untitled = Layout(null!);
        _store.StubCurrentDrafts(untitled);
        _store.GetPublishedNodeIdsAsync(Arg.Any<CancellationToken>()).Returns((HashSet<Guid>)null!);
        _pageSets.GetPagesWithUnpublishedChangesAsync(Arg.Any<IEnumerable<Guid>>(), Arg.Any<CancellationToken>()).Returns((HashSet<Guid>)null!);

        var vm = (PageLayoutIndexViewModel)await Admin.GetIndexViewModelAsync();

        Assert.Multiple(() =>
        {
            Assert.That(vm.PageLayouts.Single().Title, Is.Empty);
            Assert.That(vm.PageLayouts.Single().IsSiteDefault, Is.False);
        });
    }

    [Test]
    public async Task GetUpsertAndRestoreViewModels_MapTheLayout()
    {
        var layout = Layout("Default", "_LayoutAdmin");
        _store.GetCurrentDraftAsync(layout.Version.NodeId, Arg.Any<CancellationToken>()).Returns(layout);
        _store.GetVersionAsync(layout.VersionId, Arg.Any<CancellationToken>()).Returns(layout);

        var upsert = (PageLayoutUpsertViewModel?)await _model.GetUpsertViewModelAsync(layout.Version.NodeId, new QueryCollection());
        var restore = (PageLayoutUpsertViewModel?)await _model.GetRestoreVersionViewModelAsync(layout.VersionId);

        Assert.Multiple(() =>
        {
            Assert.That(upsert!.ViewName, Is.EqualTo("_LayoutAdmin"));
            Assert.That(upsert.Title, Is.EqualTo("Default"));
            Assert.That(restore!.ViewName, Is.EqualTo("_LayoutAdmin"));
        });
    }

    [Test]
    public async Task SaveUpsertAsync_NotesTheChange_AndRecordsHistoryOnSuccessOnly()
    {
        var nodeId = Guid.NewGuid();
        _store.SaveDraftAsync(Arg.Any<PageLayoutDTO>(), Arg.Any<int?>(), Arg.Any<CancellationToken>())
            .Returns(new ContentWriteResult(true, NodeId: nodeId), new ContentWriteResult(true, NodeId: nodeId), new ContentWriteResult(false, "nope"));

        var created = await _model.SaveUpsertAsync(new PageLayoutUpsertViewModel { Title = "Default", ViewName = "_Layout" });
        var edited = await _model.SaveUpsertAsync(new PageLayoutUpsertViewModel { NodeId = nodeId, Title = "Default", ViewName = "_Layout" });
        var failed = await _model.SaveUpsertAsync(new PageLayoutUpsertViewModel { NodeId = nodeId, Title = "Default", ViewName = "_Layout" });

        Assert.Multiple(() =>
        {
            Assert.That(created.Success && edited.Success, Is.True);
            Assert.That(failed, Is.EqualTo(new AdminSaveResult(false, "nope")));
        });
        _scope.Received(1).UseChangeNote("Layout created");
        _scope.Received(2).UseChangeNote("Layout edited");
        await _history.Received(1).RecordDraftAsync(nodeId, "Layout created", Arg.Any<CancellationToken>());
        await _history.Received(1).RecordDraftAsync(nodeId, "Layout edited", Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task RestoreVersionAsync_RecordsTheRestoreInHistory()
    {
        var nodeId = Guid.NewGuid();
        var restored = Layout("Default", nodeId: nodeId);
        restored.Version.ChangeNote = "Restored from version 2";
        _store.RestoreAsync(restored.VersionId, Arg.Any<CancellationToken>())
            .Returns(new ContentWriteResult(true, VersionId: restored.VersionId, NodeId: nodeId));
        _store.GetVersionAsync(restored.VersionId, Arg.Any<CancellationToken>()).Returns(restored);

        var ok = await _model.RestoreVersionAsync(restored.VersionId);
        _store.RestoreAsync(Arg.Is<Guid>(g => g != restored.VersionId), Arg.Any<CancellationToken>()).Returns(new ContentWriteResult(false, "gone"));
        var missing = await _model.RestoreVersionAsync(Guid.NewGuid());

        Assert.Multiple(() =>
        {
            Assert.That(ok.Success, Is.True);
            Assert.That(missing, Is.EqualTo(new AdminSaveResult(false, "gone")));
        });
        await _history.Received(1).RecordDraftAsync(nodeId, "Layout: Restored from version 2", Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task RestoreVersionAsync_RestoredVersionUnreadable_UsesAGenericNote()
    {
        var nodeId = Guid.NewGuid();
        _store.RestoreAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(new ContentWriteResult(true, NodeId: nodeId));

        await _model.RestoreVersionAsync(Guid.NewGuid());

        await _history.Received(1).RecordDraftAsync(nodeId, "Layout: Restored an earlier version", Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task PublishAsync_PublishesTheLayoutThenItsZones_AndCapturesHistory()
    {
        var nodeId = Guid.NewGuid();
        _store.PublishAsync(nodeId, Arg.Any<CancellationToken>()).Returns(new ContentWriteResult(true));
        _zones.PublishPageZonesAsync(nodeId, Arg.Any<CancellationToken>()).Returns(new PageZonePublishResult([], []));

        var result = await _model.PublishAsync(nodeId);

        Assert.That(result.Success, Is.True);
        await _history.Received(1).RecordPublishedAsync(nodeId, Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task PublishLayoutAsync_ZoneFailures_AreReported_StoreFailureStopsEarly()
    {
        var nodeId = Guid.NewGuid();
        _store.PublishAsync(nodeId, Arg.Any<CancellationToken>()).Returns(new ContentWriteResult(true), new ContentWriteResult(false, "stale"));
        _zones.PublishPageZonesAsync(nodeId, Arg.Any<CancellationToken>()).Returns(new PageZonePublishResult([], ["Widget A failed."]));

        var partial = await _model.PublishLayoutAsync(nodeId);
        var failed = await _model.PublishLayoutAsync(nodeId);

        Assert.Multiple(() =>
        {
            Assert.That(partial, Is.EqualTo((false, (string?)"Layout published; some zone changes failed: Widget A failed.")));
            Assert.That(failed, Is.EqualTo((false, (string?)"stale")));
        });
        await _zones.Received(1).PublishPageZonesAsync(nodeId, Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task PublishZoneItemsAsync_PublishesThoseItems_AndCapturesHistory()
    {
        var nodeId = Guid.NewGuid();
        Guid[] items = [Guid.NewGuid()];
        var published = new PageZonePublishResult([], []);
        _zones.PublishPageZoneItemsAsync(nodeId, items, Arg.Any<CancellationToken>()).Returns(published);

        Assert.That(await _model.PublishZoneItemsAsync(nodeId, items), Is.SameAs(published));
        await _history.Received(1).RecordPublishedAsync(nodeId, Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task TryDeleteVersionAsync_CapturedVersion_IsRefused_OtherwiseDeleted()
    {
        var captured = Guid.NewGuid();
        var free = Guid.NewGuid();
        const string inHistory = "This version is part of the page history entry from 2026-10-01 09:30 UTC.";
        _deletionHook.RefuseAsync(captured, Arg.Any<CancellationToken>()).Returns(inHistory);
        _store.DeleteVersionAsync(free, Arg.Any<CancellationToken>()).Returns(true);

        Assert.Multiple(async () =>
        {
            Assert.That(await _model.TryDeleteVersionAsync(captured), Is.EqualTo((false, (string?)inHistory)));
            Assert.That(await _model.TryDeleteVersionAsync(free), Is.EqualTo((true, (string?)null)));
            Assert.That(await _model.DeleteVersionAsync(free), Is.True);
            Assert.That(await _model.DeleteVersionAsync(Guid.NewGuid()), Is.False);
        });
    }

    [Test]
    public async Task TryDeleteAsync_SiteDefault_IsRefused()
    {
        var nodeId = Guid.NewGuid();
        _sites.GetSitesUsingDefaultPageLayoutAsync(nodeId, Arg.Any<CancellationToken>()).Returns([SiteId]);

        Assert.That(await _model.TryDeleteAsync(nodeId), Is.EqualTo((false, (string?)PageLayoutModel.SiteDefaultDeleteMessage, 0)));
        await _store.DidNotReceive().DeleteAsync(Arg.Any<Guid>(), Arg.Any<bool>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task DeleteSelf_DeletesItsZonesThenItself()
    {
        // The permanent delete a purge runs.
        var nodeId = Guid.NewGuid();
        _store.DeleteAsync(nodeId, false, Arg.Any<CancellationToken>()).Returns(true);

        Assert.That(await ((IContentDeleter)_model).DeleteSelfAsync(nodeId), Is.True);
        Received.InOrder(() =>
        {
            _zones.DeletePageZonesAsync(nodeId, Arg.Any<CancellationToken>());
            _store.DeleteAsync(nodeId, false, Arg.Any<CancellationToken>());
        });
    }

    [Test]
    public async Task TryDeleteAsync_OtherLayout_MovesToTheRecycleBin()
    {
        // Its zones are members of the same bin entry: nothing is removed until a purge.
        var nodeId = Guid.NewGuid();

        var result = await _model.TryDeleteAsync(nodeId);

        Assert.That(result.Success, Is.True);
        await _zones.DidNotReceive().DeletePageZonesAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>());
        await _store.DidNotReceive().DeleteAsync(Arg.Any<Guid>(), Arg.Any<bool>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task UnpublishAsync_TakesTheLayoutAndItsVariantsZoneItemsOffline()
    {
        var nodeId = Guid.NewGuid();
        _store.UnpublishAsync(nodeId, Arg.Any<CancellationToken>()).Returns(new ContentWriteResult(true));

        var result = await NewModel().UnpublishAsync(nodeId);

        Assert.That(result.Success, Is.True);
        await _zones.Received(1).UnpublishRootZoneVariantAsync(nodeId, Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task UnpublishAsync_Failed_LeavesTheZonesAlone()
    {
        var nodeId = Guid.NewGuid();
        _store.UnpublishAsync(nodeId, Arg.Any<CancellationToken>()).Returns(new ContentWriteResult(false, "nope"));

        var result = await NewModel().UnpublishAsync(nodeId);

        Assert.That(result.Success, Is.False);
        await _zones.DidNotReceive().UnpublishRootZoneVariantAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task DeleteVariantAsync_TakesTheDeletedVariantsZoneItemsOffline()
    {
        var nodeId = Guid.NewGuid();
        var fr = new ContentVariant("fr", string.Empty);
        var variants = new ContentVariantScope();
        // The layout has a default-variant version too, so the fr delete is an ordinary variant delete.
        var layout = Layout("L", nodeId: nodeId);
        var frLayout = Layout("L fr", nodeId: nodeId);
        frLayout.Version.Culture = "fr";
        frLayout.Version.State = ContentVersionState.Draft;
        _store.GetAllVersionsAsync(nodeId, Arg.Any<CancellationToken>()).Returns([layout, frLayout]);
        _store.DeleteVariantAsync(nodeId, fr, Arg.Any<CancellationToken>()).Returns(new ContentWriteResult(true));
        ContentVariant? seen = null;
        _zones.UnpublishRootZoneVariantAsync(nodeId, Arg.Any<CancellationToken>())
            .Returns(_ => { seen = variants.Current; return new List<Guid>(); });
        var model = new PageLayoutModel(_store, _mapper, _zones, _history, _sites, new ContentWriteServices(_scope, TestSupport.AcceptingBinder(), TestSupport.PassThroughDeletes(), variantScope: variants));

        var result = await model.DeleteVariantAsync(nodeId, "fr", string.Empty);

        Assert.Multiple(() =>
        {
            Assert.That(result.Success, Is.True);
            Assert.That(seen, Is.EqualTo(fr));
        });
    }

    [Test]
    public async Task GetIndexViewModelAsync_FlagsLayoutsMissingInThePublicTheme()
    {
        var present = Layout("Present", "_Layout");
        var missing = Layout("Missing", "_LayoutGone");
        _store.StubCurrentDrafts(present, missing);
        _store.GetPublishedNodeIdsAsync(Arg.Any<CancellationToken>()).Returns([]);
        _pageSets.GetPagesWithUnpublishedChangesAsync(Arg.Any<IEnumerable<Guid>>(), Arg.Any<CancellationToken>()).Returns([]);
        var themeViews = Substitute.For<IThemeViewDiscovery>();
        themeViews.IsLayoutMissingFromPublicTheme("_Layout").Returns(false);
        themeViews.IsLayoutMissingFromPublicTheme("_LayoutGone").Returns(true);
        var admin = new PageLayoutAdminHandler(_model, _store, _pageSets, _sites, _siteContext, themeViews: themeViews);

        var vm = (PageLayoutIndexViewModel)await admin.GetIndexViewModelAsync();

        Assert.That(vm.PageLayouts.ToDictionary(l => l.Title, l => l.MissingInPublicTheme),
            Is.EqualTo(new Dictionary<string, bool> { ["Present"] = false, ["Missing"] = true }));
    }

}
