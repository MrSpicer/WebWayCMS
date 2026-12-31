using Microsoft.AspNetCore.Http;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Attributes;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.PageSets;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Data.Services.Variants;
using WebWayCMS.Models.Page;
using WebWayCMS.Pages;
using WebWayCMS.Services.ContentWriting;
using WebWayCMS.Services;
using WebWayCMS.Models.Shared;

namespace WebWayCMS.Core.Tests;

[TestFixture]
public class PageRouteProjectionTests
{
    private IContentStore<PageDTO> _store = null!;
    private IContentStore<RouteDTO> _routeStore = null!;
    private ICMSRouteService _routeService = null!;
    private IRouteRegistrationService _routeRegistration = null!;
    private IContentZoneService _zones = null!;
    private IPageSetRecorder _history = null!;
    private ICmsTransaction _transaction = null!;
    private ICMSRouteRegistry _routeRegistry = null!;
    private PageModel _model = null!;

    [SetUp]
    public void SetUp()
    {
        _store = Substitute.For<IContentStore<PageDTO>>();
        _routeStore = Substitute.For<IContentStore<RouteDTO>>();
        _routeService = Substitute.For<ICMSRouteService>();
        _routeRegistration = Substitute.For<IRouteRegistrationService>();
        _zones = Substitute.For<IContentZoneService>();
        _history = Substitute.For<IPageSetRecorder>();
        _transaction = TestSupport.PassThroughTransaction();
        _routeRegistry = RegistrySubstitutes.Routes();

        _store.PublishAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(new ContentWriteResult(true, VersionId: Guid.NewGuid()));
        _store.FindCurrentDraftsRelatedAsync(Arg.Any<string>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(new List<PageDTO>());
        _store.FindCurrentDraftsWithoutRelationAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(new List<PageDTO>());
        _store.GetAllCurrentDraftsAsync(Arg.Any<CancellationToken>())
            .Returns(new List<PageDTO>());
        _routeStore.SaveDraftAsync(Arg.Any<RouteDTO>(), Arg.Any<int?>(), Arg.Any<CancellationToken>())
            .Returns(new ContentWriteResult(true, NodeId: Guid.NewGuid()));
        _routeStore.PublishAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(new ContentWriteResult(true, VersionId: Guid.NewGuid()));
        _routeService.UpsertAsync(Arg.Any<CMSRouteDTO>(), Arg.Any<CancellationToken>())
            .Returns(ci => (true, (string?)null, (CMSRouteDTO?)ci.Arg<CMSRouteDTO>()));
        _routeService.GetByOwningContentAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(new List<CMSRouteDTO>());
        _routeService.IsPatternAvailableAsync(Arg.Any<string>(), Arg.Any<Guid?>(), Arg.Any<Guid?>(), Arg.Any<CancellationToken>())
            .Returns(true);
        _zones.PublishPageZonesAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(new PageZonePublishResult([], []));
        _zones.GetLiveTreeItemsForPageAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(new PageTreeLiveItems([], []));
        _zones.GetDescendantItemNodeIdsAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(new List<Guid>());

        _model = new PageModel(_store, TestSupport.CreateMapper(), RegistrySubstitutes.PageControllers(), _routeRegistration, _routeService, _zones, _history, _routeStore, _transaction, _routeRegistry, new ContentWriteServices(Substitute.For<IChangeSetScope>(), TestSupport.AcceptingBinder(), TestSupport.PassThroughDeletes()));
    }

    private PageModel NewModel(IContentVariantScope scope)
        => new PageModel(_store, TestSupport.CreateMapper(), RegistrySubstitutes.PageControllers(), _routeRegistration, _routeService, _zones, _history, _routeStore, _transaction, _routeRegistry, new ContentWriteServices(Substitute.For<IChangeSetScope>(), TestSupport.AcceptingBinder(), TestSupport.PassThroughDeletes()), scope);

    [Test]
    public async Task PublishPageAsync_NonDefaultVariant_LeavesTheSharedRoutesAlone()
    {
        var scope = new ContentVariantScope();
        using var _ = scope.Use(new ContentVariant("fr", string.Empty));
        var model = NewModel(scope);

        var page = Page(slug: "bonjour", routeIds: Guid.NewGuid());
        page.Version.Culture = "fr";
        _store.GetCurrentDraftAsync(page.Version.Node.Id, Arg.Any<CancellationToken>()).Returns(page);

        var result = await model.PublishPageAsync(page.Version.Node.Id);

        Assert.That(result.Success, Is.True);
        await _routeStore.DidNotReceive().PublishAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>());
        await _routeService.DidNotReceive().UpsertAsync(Arg.Any<CMSRouteDTO>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task PublishPageAsync_NonDefaultVariant_WithATranslatedRouteItem_ProjectsThatCulturesRow()
    {
        var scope = new ContentVariantScope();
        using var _ = scope.Use(new ContentVariant("fr", string.Empty));
        var model = NewModel(scope);
        var routeId = Guid.NewGuid();
        var page = Page(slug: "bonjour", routeIds: routeId);
        page.Version.Culture = "fr";
        _store.GetCurrentDraftAsync(page.Version.Node.Id, Arg.Any<CancellationToken>()).Returns(page);
        var route = Route(routeId, RouteMode.Explicit, "/a-propos");
        route.Version.Culture = "fr";
        _routeStore.GetCurrentDraftAsync(routeId, Arg.Any<CancellationToken>()).Returns(route);

        var result = await model.PublishPageAsync(page.Version.Node.Id);

        Assert.That(result.Success, Is.True);
        await _routeStore.Received(1).PublishAsync(routeId, Arg.Any<CancellationToken>());
        await _routeService.Received(1).UpsertAsync(
            Arg.Is<CMSRouteDTO>(r => r.Culture == "fr" && r.Pattern == "/a-propos" && r.RouteNodeId == routeId),
            Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task PublishPageAsync_NonDefaultVariant_DerivedRoute_UsesTheParentsCultureRow()
    {
        var scope = new ContentVariantScope();
        using var _ = scope.Use(new ContentVariant("fr", string.Empty));
        var model = NewModel(scope);
        var parentId = Guid.NewGuid();
        var routeId = Guid.NewGuid();
        var page = Page(slug: "enfant", parentId: parentId, routeIds: routeId);
        page.Version.Culture = "fr";
        _store.GetCurrentDraftAsync(page.Version.Node.Id, Arg.Any<CancellationToken>()).Returns(page);
        var route = Route(routeId, RouteMode.Derived);
        route.Version.Culture = "fr";
        _routeStore.GetCurrentDraftAsync(routeId, Arg.Any<CancellationToken>()).Returns(route);
        _routeService.GetByOwningContentAsync(parentId, Arg.Any<CancellationToken>())
            .Returns(new List<CMSRouteDTO>
            {
                new() { Pattern = "/parents", Culture = string.Empty },
                new() { Pattern = "/a-propos", Culture = "fr" }
            });

        var result = await model.PublishPageAsync(page.Version.Node.Id);

        Assert.That(result.Success, Is.True);
        await _routeService.Received(1).UpsertAsync(
            Arg.Is<CMSRouteDTO>(r => r.Culture == "fr" && r.Pattern == "/a-propos/enfant"),
            Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task PublishPageAsync_NonDefaultVariant_UntranslatedDerivedRoute_ProjectsTheTranslatedSlug()
    {
        var scope = new ContentVariantScope();
        using var _ = scope.Use(new ContentVariant("fr", string.Empty));
        var model = NewModel(scope);
        var routeId = Guid.NewGuid();
        var page = Page(slug: "bonjour", routeIds: routeId);
        page.Version.Culture = "fr";
        _store.GetCurrentDraftAsync(page.Version.Node.Id, Arg.Any<CancellationToken>()).Returns(page);
        // The route item exists only in the default language.
        var route = Route(routeId, RouteMode.Derived);
        _routeStore.GetCurrentDraftAsync(routeId, Arg.Any<CancellationToken>())
            .Returns(_ => scope.Current == ContentVariant.Default ? route : null);

        var result = await model.PublishPageAsync(page.Version.Node.Id);

        Assert.That(result.Success, Is.True);
        await _routeStore.DidNotReceive().PublishAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>());
        await _routeService.Received(1).UpsertAsync(
            Arg.Is<CMSRouteDTO>(r => r.Culture == "fr" && r.Pattern == "/bonjour" && r.RouteNodeId == routeId),
            Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task PublishPageAsync_NonDefaultVariant_UntranslatedExplicitRoute_GetsNoRow()
    {
        var scope = new ContentVariantScope();
        using var _ = scope.Use(new ContentVariant("fr", string.Empty));
        var model = NewModel(scope);
        var routeId = Guid.NewGuid();
        var page = Page(slug: "bonjour", routeIds: routeId);
        page.Version.Culture = "fr";
        _store.GetCurrentDraftAsync(page.Version.Node.Id, Arg.Any<CancellationToken>()).Returns(page);
        var route = Route(routeId, RouteMode.Explicit, "/about");
        _routeStore.GetCurrentDraftAsync(routeId, Arg.Any<CancellationToken>())
            .Returns(_ => scope.Current == ContentVariant.Default ? route : null);

        var result = await model.PublishPageAsync(page.Version.Node.Id);

        Assert.That(result.Success, Is.True);
        await _routeService.DidNotReceive().UpsertAsync(Arg.Any<CMSRouteDTO>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task PublishPageAsync_SegmentVariant_LeavesCultureRoutesAlone()
    {
        var scope = new ContentVariantScope();
        using var _ = scope.Use(new ContentVariant("fr", "vip"));
        var model = NewModel(scope);
        var pageId = Guid.NewGuid();
        var routeId = Guid.NewGuid();
        var page = Page(pageId, slug: "bonjour", routeIds: routeId);
        page.Version.Culture = "fr";
        page.Version.Segment = "vip";
        _store.GetCurrentDraftAsync(pageId, Arg.Any<CancellationToken>()).Returns(page);

        var result = await model.PublishPageAsync(pageId);

        Assert.That(result.Success, Is.True);
        await _zones.Received(1).PublishPageZonesAsync(pageId, Arg.Any<CancellationToken>());
        await _routeService.DidNotReceive().UpsertAsync(Arg.Any<CMSRouteDTO>(), Arg.Any<CancellationToken>());
        await _routeService.DidNotReceive().DeleteAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>());
        await _routeStore.DidNotReceive().PublishAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task UnpublishPageAsync_SegmentVariant_LeavesCultureRoutesAlone()
    {
        var scope = new ContentVariantScope();
        using var _ = scope.Use(new ContentVariant("fr", "vip"));
        var model = NewModel(scope);
        var pageId = Guid.NewGuid();
        _store.UnpublishAsync(pageId, Arg.Any<CancellationToken>()).Returns(new ContentWriteResult(true));
        _zones.UnpublishRootZoneVariantAsync(pageId, Arg.Any<CancellationToken>()).Returns(new List<Guid>());

        var result = await model.UnpublishPageAsync(pageId);

        Assert.That(result.Success, Is.True);
        await _zones.Received(1).UnpublishRootZoneVariantAsync(pageId, Arg.Any<CancellationToken>());
        await _routeRegistration.DidNotReceive().UnregisterContentRoutesAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>());
        await _routeService.DidNotReceive().DeleteByOwningContentsInCultureAsync(
            Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task PublishPageAsync_TranslatedPage_RegistersTheRouteOfAnUntranslatedWidget()
    {
        var scope = new ContentVariantScope();
        using var _ = scope.Use(new ContentVariant("fr", string.Empty));
        var model = NewModel(scope);
        var pageId = Guid.NewGuid();
        var routeId = Guid.NewGuid();
        var page = Page(pageId, slug: "bonjour", routeIds: routeId);
        page.Version.Culture = "fr";
        _store.GetCurrentDraftAsync(pageId, Arg.Any<CancellationToken>()).Returns(page);
        var route = Route(routeId, RouteMode.Derived);
        route.Version.Culture = "fr";
        _routeStore.GetCurrentDraftAsync(routeId, Arg.Any<CancellationToken>()).Returns(route);
        var widget = new ContentZoneItemDTO
        {
            ComponentName = "Article",
            IsActive = true,
            MetadataJson = "{}",
            Version = new ContentVersion { Node = new ContentNode { Id = Guid.NewGuid() } }
        };
        _zones.GetLiveTreeItemsForPageAsync(pageId, Arg.Any<CancellationToken>())
            .Returns(new PageTreeLiveItems([widget], []));
        var routeCalls = 0;
        _routeService.GetByOwningContentAsync(pageId, Arg.Any<CancellationToken>())
            .Returns(_ =>
            {
                routeCalls++;
                return routeCalls < 3
                    ? new List<CMSRouteDTO>()
                    : new List<CMSRouteDTO> { new() { Pattern = "/bonjour", Culture = "fr", OwningContentNodeId = pageId } };
            });
        _routeRegistration.TryRegisterWidgetRoutesAsync(
                Arg.Any<string>(), Arg.Any<Guid>(), Arg.Any<Guid?>(), Arg.Any<bool>(), Arg.Any<string?>(), Arg.Any<CancellationToken>())
            .Returns((true, (string?)null));

        var result = await model.PublishPageAsync(pageId);

        Assert.That(result.Success, Is.True);
        await _routeRegistration.Received(1).TryRegisterWidgetRoutesAsync(
            "Article", widget.Version.Node.Id, pageId, true, widget.MetadataJson, Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task UnpublishPageAsync_NonDefaultVariant_RemovesOnlyItsCulturesRows()
    {
        var scope = new ContentVariantScope();
        using var _ = scope.Use(new ContentVariant("fr", string.Empty));
        var model = NewModel(scope);
        var pageId = Guid.NewGuid();
        _store.UnpublishAsync(pageId, Arg.Any<CancellationToken>())
            .Returns(new ContentWriteResult(true));

        var result = await model.UnpublishPageAsync(pageId);

        Assert.That(result.Success, Is.True);
        // The translation's own URL goes; the default culture's rows (and every other variant's) stay.
        await _routeRegistration.Received(1).UnregisterContentRoutesAsync(pageId, Arg.Any<CancellationToken>());
        await _routeService.Received(1).DeleteByOwningContentsInCultureAsync(
            Arg.Any<IReadOnlyCollection<Guid>>(), "fr", Arg.Any<CancellationToken>());
        await _routeService.DidNotReceive().DeleteByOwningContentsAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>());
    }

    /// <summary>A route table the substitutes read and write: rows per owning page.</summary>
    private Dictionary<Guid, List<CMSRouteDTO>> StatefulRoutes()
    {
        var table = new Dictionary<Guid, List<CMSRouteDTO>>();
        _routeService.GetByOwningContentAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(ci => table.TryGetValue(ci.Arg<Guid>(), out var rows) ? rows.ToList() : new List<CMSRouteDTO>());
        _routeService.UpsertAsync(Arg.Any<CMSRouteDTO>(), Arg.Any<CancellationToken>())
            .Returns(ci =>
            {
                var row = ci.Arg<CMSRouteDTO>();
                var rows = table.TryGetValue(row.OwningContentNodeId!.Value, out var existing) ? existing : table[row.OwningContentNodeId.Value] = [];
                rows.RemoveAll(r => r.Culture == row.Culture && r.RouteNodeId == row.RouteNodeId);
                rows.Add(row);
                return (true, (string?)null, (CMSRouteDTO?)row);
            });
        _routeService.DeleteByOwningContentsInCultureAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(ci =>
            {
                var count = 0;
                foreach (var id in ci.Arg<IReadOnlyCollection<Guid>>())
                    count += table.GetValueOrDefault(id)?.RemoveAll(r => r.Culture == ci.Arg<string>()) ?? 0;
                return count;
            });
        // The page's own rows in the write culture (the registration service unregisters the variant's culture).
        _routeRegistration.UnregisterContentRoutesAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(ci =>
            {
                table.GetValueOrDefault(ci.Arg<Guid>())?.RemoveAll(r => r.Culture == "fr");
                return Task.CompletedTask;
            });
        return table;
    }

    private static ContentZoneItemDTO Widget(string componentName) => new()
    {
        ComponentName = componentName,
        IsActive = true,
        MetadataJson = "{}",
        Version = new ContentVersion { Node = new ContentNode { Id = Guid.NewGuid() } }
    };

    private static CMSRouteDTO DerivedRow(Guid ownerId, Guid routeId, string pattern, string culture = "") => new()
    {
        Pattern = pattern,
        Culture = culture,
        OwningContentNodeId = ownerId,
        OwningContentType = "Page",
        RouteNodeId = routeId,
        DataTokensJson = "{\"RouteMode\":\"Derived\"}"
    };

    /// <summary>A child page of <paramref name="parentId"/> live in fr, with a Derived route item live in the default.</summary>
    private PageDTO LiveFrChild(Guid parentId, Guid childRouteId)
    {
        var child = Page(parentId: parentId, slug: "article", routeIds: [childRouteId]);
        child.Version.Culture = "fr";
        child.Version.State = ContentVersionState.Published;
        _store.GetAllVersionsAsync(child.Version.Node.Id, Arg.Any<CancellationToken>()).Returns(new List<PageDTO> { child });
        _routeStore.GetAllVersionsAsync(childRouteId, Arg.Any<CancellationToken>())
            .Returns(new List<RouteDTO> { Route(childRouteId, RouteMode.Derived) });
        return child;
    }

    [Test]
    public async Task PublishPageAsync_FirstTranslatedPublishWithANewSlug_MovesTheTranslatedChildren()
    {
        var scope = new ContentVariantScope();
        using var _ = scope.Use(new ContentVariant("fr", string.Empty));
        var model = NewModel(scope);
        var routeId = Guid.NewGuid();
        var childRouteId = Guid.NewGuid();
        var parent = Page(slug: "journal", routeIds: routeId);
        parent.Version.Culture = "fr";
        var parentId = parent.Version.Node.Id;
        var child = LiveFrChild(parentId, childRouteId);
        var childId = child.Version.Node.Id;
        _store.GetCurrentDraftAsync(parentId, Arg.Any<CancellationToken>()).Returns(parent);
        _store.GetAllCurrentDraftsAsync(Arg.Any<CancellationToken>()).Returns(new List<PageDTO> { parent, child });
        var route = Route(routeId, RouteMode.Derived);
        _routeStore.GetCurrentDraftAsync(routeId, Arg.Any<CancellationToken>())
            .Returns(_ => scope.Current == ContentVariant.Default ? route : null);
        var table = StatefulRoutes();
        // The parent is live in the default only (/blog); the child's fr row derived from it.
        table[parentId] = [DerivedRow(parentId, routeId, "/blog")];
        table[childId] = [DerivedRow(childId, childRouteId, "/blog/article", "fr")];

        var result = await model.PublishPageAsync(parentId);

        Assert.Multiple(() =>
        {
            Assert.That(result.Success, Is.True, result.ErrorMessage);
            Assert.That(result.DescendantsUpdated, Is.EqualTo(1));
            Assert.That(table[childId].Single(r => r.Culture == "fr").Pattern, Is.EqualTo("/journal/article"));
        });
    }

    [Test]
    public async Task PublishPageAsync_FirstTranslatedPublishWithTheDefaultSlug_LeavesTheChildrenAlone()
    {
        var scope = new ContentVariantScope();
        using var _ = scope.Use(new ContentVariant("fr", string.Empty));
        var model = NewModel(scope);
        var routeId = Guid.NewGuid();
        var parent = Page(slug: "blog", routeIds: routeId);
        parent.Version.Culture = "fr";
        var parentId = parent.Version.Node.Id;
        _store.GetCurrentDraftAsync(parentId, Arg.Any<CancellationToken>()).Returns(parent);
        var route = Route(routeId, RouteMode.Derived);
        _routeStore.GetCurrentDraftAsync(routeId, Arg.Any<CancellationToken>())
            .Returns(_ => scope.Current == ContentVariant.Default ? route : null);
        var table = StatefulRoutes();
        table[parentId] = [DerivedRow(parentId, routeId, "/blog")];

        var result = await model.PublishPageAsync(parentId);

        Assert.That(result.DescendantsUpdated, Is.EqualTo(0));
        await _store.DidNotReceive().GetAllCurrentDraftsAsync(Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task UnpublishPageAsync_Translation_MovesItsTranslatedChildrenBackUnderTheDefaultUrl()
    {
        var scope = new ContentVariantScope();
        using var _ = scope.Use(new ContentVariant("fr", string.Empty));
        var model = NewModel(scope);
        var routeId = Guid.NewGuid();
        var childRouteId = Guid.NewGuid();
        var parentId = Guid.NewGuid();
        var parent = Page(parentId, slug: "journal", routeIds: routeId);
        var child = LiveFrChild(parentId, childRouteId);
        var childId = child.Version.Node.Id;
        _store.UnpublishAsync(parentId, Arg.Any<CancellationToken>()).Returns(new ContentWriteResult(true));
        _store.GetAllCurrentDraftsAsync(Arg.Any<CancellationToken>()).Returns(new List<PageDTO> { parent, child });
        var table = StatefulRoutes();
        table[parentId] = [DerivedRow(parentId, routeId, "/blog"), DerivedRow(parentId, routeId, "/journal", "fr")];
        table[childId] = [DerivedRow(childId, childRouteId, "/journal/article", "fr")];

        var result = await model.UnpublishPageAsync(parentId);

        Assert.Multiple(() =>
        {
            Assert.That(result.Success, Is.True);
            Assert.That(table[childId].Single(r => r.Culture == "fr").Pattern, Is.EqualTo("/blog/article"));
        });
    }

    [Test]
    public async Task UnpublishPageAsync_Translation_ChildRowConflict_RollsTheUnpublishBack()
    {
        var scope = new ContentVariantScope();
        using var _ = scope.Use(new ContentVariant("fr", string.Empty));
        var model = NewModel(scope);
        var routeId = Guid.NewGuid();
        var childRouteId = Guid.NewGuid();
        var parentId = Guid.NewGuid();
        var parent = Page(parentId, slug: "journal", routeIds: routeId);
        var child = LiveFrChild(parentId, childRouteId);
        _store.UnpublishAsync(parentId, Arg.Any<CancellationToken>()).Returns(new ContentWriteResult(true));
        _store.GetAllCurrentDraftsAsync(Arg.Any<CancellationToken>()).Returns(new List<PageDTO> { parent, child });
        _routeService.GetByOwningContentAsync(parentId, Arg.Any<CancellationToken>())
            .Returns(new List<CMSRouteDTO> { DerivedRow(parentId, routeId, "/blog") });
        _routeService.UpsertAsync(Arg.Any<CMSRouteDTO>(), Arg.Any<CancellationToken>())
            .Returns((false, "taken", (CMSRouteDTO?)null));

        var outcomes = CaptureTransactionOutcomes();

        var result = await model.UnpublishPageAsync(parentId);

        // The unpublish, the row deletes and the child moves go together or not at all.
        Assert.Multiple(() =>
        {
            Assert.That(result.Success, Is.False);
            Assert.That(result.ErrorMessage, Is.EqualTo("The unpublish was rolled back: the child URL '/blog/article' could not be moved. taken"));
            Assert.That(outcomes, Is.EqualTo(new[] { false }));
        });
        await _zones.DidNotReceive().UnpublishRootZoneVariantAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>());
        _routeRegistry.Received(1).Invalidate();
    }

    [Test]
    public async Task UnpublishPageAsync_StoreRefuses_RollsBackAndKeepsTheRows()
    {
        var scope = new ContentVariantScope();
        using var _ = scope.Use(new ContentVariant("fr", string.Empty));
        var model = NewModel(scope);
        var pageId = Guid.NewGuid();
        _store.UnpublishAsync(pageId, Arg.Any<CancellationToken>()).Returns(new ContentWriteResult(false, "nope"));
        var outcomes = CaptureTransactionOutcomes();

        var result = await model.UnpublishPageAsync(pageId);

        Assert.Multiple(() =>
        {
            Assert.That(result, Is.EqualTo((false, (string?)"nope")));
            Assert.That(outcomes, Is.EqualTo(new[] { false }));
        });
        await _routeRegistration.DidNotReceive().UnregisterContentRoutesAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task UnpublishPageAsync_Translation_MovesTheWidgetUrlsOfItsMovedChildren()
    {
        var scope = new ContentVariantScope();
        using var _ = scope.Use(new ContentVariant("fr", string.Empty));
        var model = NewModel(scope);
        var routeId = Guid.NewGuid();
        var childRouteId = Guid.NewGuid();
        var parentId = Guid.NewGuid();
        var parent = Page(parentId, slug: "journal", routeIds: routeId);
        var child = LiveFrChild(parentId, childRouteId);
        var childId = child.Version.Node.Id;
        _store.UnpublishAsync(parentId, Arg.Any<CancellationToken>()).Returns(new ContentWriteResult(true));
        _store.GetAllCurrentDraftsAsync(Arg.Any<CancellationToken>()).Returns(new List<PageDTO> { parent, child });
        var table = StatefulRoutes();
        table[parentId] = [DerivedRow(parentId, routeId, "/blog"), DerivedRow(parentId, routeId, "/journal", "fr")];
        table[childId] = [DerivedRow(childId, childRouteId, "/journal/article", "fr")];
        var translated = Widget("Article");
        var untranslated = Widget("Article");
        table[translated.Version.Node.Id] = [DerivedRow(translated.Version.Node.Id, Guid.NewGuid(), "/journal/article/{slug}", "fr")];
        _zones.GetLiveTreeItemsForPageAsync(childId, Arg.Any<CancellationToken>())
            .Returns(new PageTreeLiveItems([translated, untranslated], []));
        _routeRegistration.TryRegisterWidgetRoutesAsync(
                Arg.Any<string>(), Arg.Any<Guid>(), Arg.Any<Guid?>(), Arg.Any<bool>(), Arg.Any<string?>(), Arg.Any<CancellationToken>())
            .Returns((true, (string?)null));

        var result = await model.UnpublishPageAsync(parentId);

        Assert.That(result.Success, Is.True, result.ErrorMessage);
        await _routeRegistration.Received(1).TryRegisterWidgetRoutesAsync(
            "Article", translated.Version.Node.Id, childId, true, translated.MetadataJson, Arg.Any<CancellationToken>());
        // An untranslated widget never gains a URL in the culture.
        await _routeRegistration.DidNotReceive().TryRegisterWidgetRoutesAsync(
            Arg.Any<string>(), untranslated.Version.Node.Id, Arg.Any<Guid?>(), Arg.Any<bool>(), Arg.Any<string?>(), Arg.Any<CancellationToken>());
    }

    [TestCase("bad route", "bad route")]
    [TestCase(null, "Failed to register routes for widget 'Article'.")]
    public async Task UnpublishPageAsync_Translation_AMovedChildsWidgetUrlFails_ReportsIt(string? error, string expected)
    {
        var scope = new ContentVariantScope();
        using var _ = scope.Use(new ContentVariant("fr", string.Empty));
        var model = NewModel(scope);
        var routeId = Guid.NewGuid();
        var childRouteId = Guid.NewGuid();
        var parentId = Guid.NewGuid();
        var parent = Page(parentId, slug: "journal", routeIds: routeId);
        var child = LiveFrChild(parentId, childRouteId);
        var childId = child.Version.Node.Id;
        _store.UnpublishAsync(parentId, Arg.Any<CancellationToken>()).Returns(new ContentWriteResult(true));
        _store.GetAllCurrentDraftsAsync(Arg.Any<CancellationToken>()).Returns(new List<PageDTO> { parent, child });
        var table = StatefulRoutes();
        table[parentId] = [DerivedRow(parentId, routeId, "/blog"), DerivedRow(parentId, routeId, "/journal", "fr")];
        table[childId] = [DerivedRow(childId, childRouteId, "/journal/article", "fr")];
        var widget = Widget("Article");
        table[widget.Version.Node.Id] = [DerivedRow(widget.Version.Node.Id, Guid.NewGuid(), "/journal/article/{slug}", "fr")];
        _zones.GetLiveTreeItemsForPageAsync(childId, Arg.Any<CancellationToken>())
            .Returns(new PageTreeLiveItems([widget], []));
        _routeRegistration.TryRegisterWidgetRoutesAsync(
                Arg.Any<string>(), Arg.Any<Guid>(), Arg.Any<Guid?>(), Arg.Any<bool>(), Arg.Any<string?>(), Arg.Any<CancellationToken>())
            .Returns((false, error));

        var result = await model.UnpublishPageAsync(parentId);

        Assert.Multiple(() =>
        {
            Assert.That(result.Success, Is.False);
            Assert.That(result.ErrorMessage, Is.EqualTo("Page unpublished; some child pages' widget routes could not be updated: " + expected));
        });
        await _zones.Received(1).UnpublishRootZoneVariantAsync(parentId, Arg.Any<CancellationToken>());
    }

    private static PageDTO Page(Guid? nodeId = null, Guid? parentId = null, string slug = "docs",
        string controller = "GenericPage", params Guid[] routeIds)
    {
        var id = nodeId ?? Guid.NewGuid();
        var page = new PageDTO
        {
            ControllerName = controller,
            ConfigurationJson = "{}",
            Version = new ContentVersion
            {
                Node = new ContentNode { Id = id },
                Title = "Docs",
                Slug = slug,
                VersionNumber = 1,
                State = ContentVersionState.Draft,
                IsCurrentDraft = true
            }
        };
        page.Version.Relations = routeIds.Select((r, i) => new ContentRelation
        {
            Name = PageModel.RouteRelation,
            TargetNodeId = r,
            Ordinal = i,
            Kind = RelationKind.Owned
        }).ToList();
        if (parentId.HasValue)
            page.Version.Relations.Add(new ContentRelation { Name = PageModel.ParentRelation, TargetNodeId = parentId.Value, Kind = RelationKind.Containment });
        return page;
    }

    private static RouteDTO Route(Guid id, RouteMode mode, string pattern = "", string? nav = "Nav")
        => new()
        {
            Mode = mode,
            Pattern = pattern,
            NavigationName = nav,
            Version = new ContentVersion
            {
                Node = new ContentNode { Id = id },
                Title = nav ?? string.Empty,
                VersionNumber = 1,
                State = ContentVersionState.Published
            }
        };

    [Test]
    public async Task Publish_ExplicitAndDerivedRoutes_AreProjected()
    {
        var pageId = Guid.NewGuid();
        var explicitId = Guid.NewGuid();
        var derivedId = Guid.NewGuid();
        var page = Page(pageId, routeIds: [explicitId, derivedId]);
        _store.GetCurrentDraftAsync(pageId, Arg.Any<CancellationToken>()).Returns(page);
        _routeStore.GetCurrentDraftAsync(explicitId, Arg.Any<CancellationToken>())
            .Returns(Route(explicitId, RouteMode.Explicit, "/documentation"));
        _routeStore.GetCurrentDraftAsync(derivedId, Arg.Any<CancellationToken>())
            .Returns(Route(derivedId, RouteMode.Derived, nav: new string('x', 300)));

        var result = await _model.PublishPageAsync(pageId);

        Assert.Multiple(() =>
        {
            Assert.That(result.Success, Is.True);
            Assert.That(result.DescendantsUpdated, Is.EqualTo(0));
        });
        await _routeService.Received().UpsertAsync(
            Arg.Is<CMSRouteDTO>(r => r.Pattern == "/documentation" && r.RouteNodeId == explicitId),
            Arg.Any<CancellationToken>());
        await _routeService.Received().UpsertAsync(
            Arg.Is<CMSRouteDTO>(r => r.Pattern == "/docs" && r.RouteNodeId == derivedId),
            Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Publish_DerivedPrefixChange_ReprojectsLiveDescendants()
    {
        var pageId = Guid.NewGuid();
        var routeId = Guid.NewGuid();
        var childId = Guid.NewGuid();
        var childRouteId = Guid.NewGuid();
        var page = Page(pageId, routeIds: [routeId]);
        var child = Page(childId, pageId, "intro", routeIds: [childRouteId]);

        _store.GetCurrentDraftAsync(pageId, Arg.Any<CancellationToken>()).Returns(page);
        _store.GetAllCurrentDraftsAsync(Arg.Any<CancellationToken>()).Returns(new List<PageDTO> { page, child });
        _routeStore.GetCurrentDraftAsync(routeId, Arg.Any<CancellationToken>())
            .Returns(Route(routeId, RouteMode.Derived));
        _routeStore.GetCurrentDraftAsync(childRouteId, Arg.Any<CancellationToken>())
            .Returns(Route(childRouteId, RouteMode.Derived));
        _routeService.GetByOwningContentAsync(pageId, Arg.Any<CancellationToken>())
            .Returns(
                new List<CMSRouteDTO> { new() { Pattern = "/old", RouteNodeId = routeId, OwningContentNodeId = pageId } },
                new List<CMSRouteDTO> { new() { Pattern = "/docs", RouteNodeId = routeId, OwningContentNodeId = pageId } });
        // Re-projection reads the child's published page and route versions.
        child.Version.State = ContentVersionState.Published;
        _store.GetAllVersionsAsync(childId, Arg.Any<CancellationToken>()).Returns(new List<PageDTO> { child });
        _routeStore.GetAllVersionsAsync(childRouteId, Arg.Any<CancellationToken>())
            .Returns(new List<RouteDTO> { Route(childRouteId, RouteMode.Derived) });
        _routeService.GetByOwningContentAsync(childId, Arg.Any<CancellationToken>())
            .Returns(new List<CMSRouteDTO> { new() { Pattern = "/old/intro", RouteNodeId = childRouteId } });
        _routeService.GetByOwningContentAsync(Arg.Is<Guid>(g => g != pageId && g != childId), Arg.Any<CancellationToken>())
            .Returns(new List<CMSRouteDTO> { new() { Pattern = "/docs" } });

        var result = await _model.PublishPageAsync(pageId);

        Assert.Multiple(() =>
        {
            Assert.That(result.DescendantsUpdated, Is.EqualTo(1));
            Assert.That(result.ErrorMessage, Does.Contain("1 child URL"));
        });
        await _routeService.Received().UpsertAsync(
            Arg.Is<CMSRouteDTO>(r => r.Pattern == "/docs/intro" && r.RouteNodeId == childRouteId),
            Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Publish_RemovedRoute_DeletesProjectionAndRouteItem()
    {
        var pageId = Guid.NewGuid();
        var currentRouteId = Guid.NewGuid();
        var page = Page(pageId, routeIds: [currentRouteId]);
        var oldRouteId = Guid.NewGuid();
        _store.GetCurrentDraftAsync(pageId, Arg.Any<CancellationToken>()).Returns(page);
        _routeStore.GetCurrentDraftAsync(currentRouteId, Arg.Any<CancellationToken>())
            .Returns(Route(currentRouteId, RouteMode.Explicit, "/new"));
        _routeService.GetByOwningContentAsync(pageId, Arg.Any<CancellationToken>())
            .Returns(new List<CMSRouteDTO> { new() { Pattern = "/old", RouteNodeId = oldRouteId } });

        var result = await _model.PublishPageAsync(pageId);

        Assert.That(result.Success, Is.True);
        await _routeStore.Received(1).DeleteAsync(oldRouteId, false, Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Publish_ProjectionFailure_RevertsAndRestoresPreviousRoute()
    {
        var pageId = Guid.NewGuid();
        var routeId = Guid.NewGuid();
        var page = Page(pageId, routeIds: [routeId]);
        _store.GetCurrentDraftAsync(pageId, Arg.Any<CancellationToken>()).Returns(page);
        _routeStore.GetCurrentDraftAsync(routeId, Arg.Any<CancellationToken>())
            .Returns(Route(routeId, RouteMode.Explicit, "/taken"));
        var previous = new CMSRouteDTO { Pattern = "/old", RouteNodeId = routeId };
        _routeService.GetByOwningContentAsync(pageId, Arg.Any<CancellationToken>())
            .Returns(new List<CMSRouteDTO> { previous });
        _routeService.UpsertAsync(Arg.Any<CMSRouteDTO>(), Arg.Any<CancellationToken>())
            .Returns((false, "This route pattern is already in use.", (CMSRouteDTO?)null));
        var outcomes = CaptureTransactionOutcomes();

        var result = await _model.PublishPageAsync(pageId);

        // The page publish and the projection share one transaction, so the rollback (the work
        // returning false) is what restores the previous state: no compensating writes.
        Assert.Multiple(() =>
        {
            Assert.That(result.Success, Is.False);
            Assert.That(result.ErrorMessage, Does.Contain("already in use"));
            Assert.That(outcomes, Is.EqualTo(new[] { false }));
        });
        await _store.Received(1).PublishAsync(pageId, Arg.Any<CancellationToken>());
        await _store.DidNotReceiveWithAnyArgs().RevertPublishAsync(default, default, default, default);
        _routeRegistry.Received(1).Invalidate();
    }

    /// <summary>Runs the transaction's work and records what it returned (false = rolled back).</summary>
    private List<bool> CaptureTransactionOutcomes()
    {
        var outcomes = new List<bool>();
        _transaction.RunAsync(Arg.Any<Func<CancellationToken, Task<bool>>>(), Arg.Any<CancellationToken>())
            .Returns(async c =>
            {
                var committed = await c.Arg<Func<CancellationToken, Task<bool>>>()(CancellationToken.None);
                outcomes.Add(committed);
                return committed;
            });
        return outcomes;
    }

    [Test]
    public async Task CreatePage_MintsADerivedRoute()
    {
        _store.SaveDraftAsync(Arg.Any<PageDTO>(), Arg.Any<int?>(), Arg.Any<CancellationToken>())
            .Returns(new ContentWriteResult(true, NodeId: Guid.NewGuid()));
        var model = new PageModel(_store, TestSupport.CreateMapper(), ControllerRegistry(), _routeRegistration, _routeService, _zones, _history, _routeStore, _transaction, _routeRegistry, new ContentWriteServices(Substitute.For<IChangeSetScope>(), TestSupport.AcceptingBinder(), TestSupport.PassThroughDeletes()));

        var result = await model.SaveUpsertAsync(new PageUpsertViewModel { Title = "Docs", ControllerName = "GenericPage" });

        Assert.That(result.Success, Is.True);
        await _routeStore.Received(1).SaveDraftAsync(
            Arg.Is<RouteDTO>(r => r.Mode == RouteMode.Derived), null, Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task CreatePage_MintFailure_ReturnsTheError()
    {
        _routeStore.SaveDraftAsync(Arg.Any<RouteDTO>(), Arg.Any<int?>(), Arg.Any<CancellationToken>())
            .Returns(new ContentWriteResult(false, "route failed"));
        var model = new PageModel(_store, TestSupport.CreateMapper(), ControllerRegistry(), _routeRegistration, _routeService, _zones, _history, _routeStore, _transaction, _routeRegistry, new ContentWriteServices(Substitute.For<IChangeSetScope>(), TestSupport.AcceptingBinder(), TestSupport.PassThroughDeletes()));

        var result = await model.SaveUpsertAsync(new PageUpsertViewModel { Title = "Docs", ControllerName = "GenericPage" });

        Assert.Multiple(() =>
        {
            Assert.That(result.Success, Is.False);
            Assert.That(result.ErrorMessage, Is.EqualTo("route failed"));
        });
    }

    // ─── phase 3a review fixes ────────────────────────────────────────────────

    [Test]
    public void Constructor_NullTransactionOrRegistry_Throws()
    {
        Assert.Multiple(() =>
        {
            Assert.That(() => new PageModel(_store, TestSupport.CreateMapper(), RegistrySubstitutes.PageControllers(), _routeRegistration, _routeService, _zones, _history, _routeStore, null!, _routeRegistry, new ContentWriteServices(Substitute.For<IChangeSetScope>(), TestSupport.AcceptingBinder(), TestSupport.PassThroughDeletes())),
                Throws.ArgumentNullException);
            Assert.That(() => new PageModel(_store, TestSupport.CreateMapper(), RegistrySubstitutes.PageControllers(), _routeRegistration, _routeService, _zones, _history, _routeStore, _transaction, null!, new ContentWriteServices(Substitute.For<IChangeSetScope>(), TestSupport.AcceptingBinder(), TestSupport.PassThroughDeletes())),
                Throws.ArgumentNullException);
        });
    }

    [Test]
    public async Task Publish_PagePublishFails_RollsBackWithItsError()
    {
        var pageId = Guid.NewGuid();
        _store.GetCurrentDraftAsync(pageId, Arg.Any<CancellationToken>()).Returns(Page(pageId, routeIds: [Guid.NewGuid()]));
        _store.PublishAsync(pageId, Arg.Any<CancellationToken>()).Returns(new ContentWriteResult(false, "stale"));
        var outcomes = CaptureTransactionOutcomes();

        var result = await _model.PublishPageAsync(pageId);

        Assert.Multiple(() =>
        {
            Assert.That(result, Is.EqualTo((false, (string?)"stale", 0)));
            Assert.That(outcomes, Is.EqualTo(new[] { false }));
        });
        await _routeStore.DidNotReceiveWithAnyArgs().PublishAsync(default, default);
    }

    [Test]
    public async Task Publish_MissingRouteItem_FailsNamingTheRoute_AndKeepsThePreviousRows()
    {
        var pageId = Guid.NewGuid();
        var goneId = Guid.NewGuid();
        var unknownId = Guid.NewGuid();
        _store.GetCurrentDraftAsync(pageId, Arg.Any<CancellationToken>()).Returns(Page(pageId, routeIds: [goneId]));
        _routeService.GetByOwningContentAsync(pageId, Arg.Any<CancellationToken>())
            .Returns(new List<CMSRouteDTO> { new() { Id = Guid.NewGuid(), Pattern = "/docs", RouteNodeId = goneId } });
        var outcomes = CaptureTransactionOutcomes();

        var known = await _model.PublishPageAsync(pageId);
        _store.GetCurrentDraftAsync(pageId, Arg.Any<CancellationToken>()).Returns(Page(pageId, routeIds: [unknownId]));
        var unknown = await _model.PublishPageAsync(pageId);

        Assert.Multiple(() =>
        {
            Assert.That(known.Success, Is.False);
            Assert.That(known.ErrorMessage, Is.EqualTo("Route '/docs' no longer exists; edit the page's routes and publish again."));
            Assert.That(unknown.ErrorMessage, Does.StartWith($"Route '{unknownId}' no longer exists"));
            Assert.That(outcomes, Is.EqualTo(new[] { false, false }));
        });
        await _routeService.DidNotReceiveWithAnyArgs().DeleteAsync(default, default);
        await _routeStore.DidNotReceiveWithAnyArgs().DeleteAsync(default, default, default);
    }

    [Test]
    public async Task Publish_FirstPublishWithTwoRoutes_SecondCollides_RollsBackBoth()
    {
        var pageId = Guid.NewGuid();
        var firstId = Guid.NewGuid();
        var secondId = Guid.NewGuid();
        _store.GetCurrentDraftAsync(pageId, Arg.Any<CancellationToken>()).Returns(Page(pageId, routeIds: [firstId, secondId]));
        _routeStore.GetCurrentDraftAsync(firstId, Arg.Any<CancellationToken>()).Returns(Route(firstId, RouteMode.Explicit, "/free"));
        _routeStore.GetCurrentDraftAsync(secondId, Arg.Any<CancellationToken>()).Returns(Route(secondId, RouteMode.Explicit, "/taken"));
        _routeService.UpsertAsync(Arg.Is<CMSRouteDTO>(r => r.Pattern == "/taken"), Arg.Any<CancellationToken>())
            .Returns((false, "This route pattern is already in use by another content item.", (CMSRouteDTO?)null));
        var outcomes = CaptureTransactionOutcomes();

        var result = await _model.PublishPageAsync(pageId);

        // The first row and both route publishes were written inside the transaction the work rolled back.
        Assert.Multiple(() =>
        {
            Assert.That(result.Success, Is.False);
            Assert.That(result.ErrorMessage, Does.Contain("already in use"));
            Assert.That(outcomes, Is.EqualTo(new[] { false }));
        });
        await _routeService.Received(1).UpsertAsync(Arg.Is<CMSRouteDTO>(r => r.Pattern == "/free"), Arg.Any<CancellationToken>());
        await _zones.DidNotReceiveWithAnyArgs().PublishPageZonesAsync(default, default);
        await _history.DidNotReceiveWithAnyArgs().RecordPublishedAsync(default, default);
    }

    /// <summary>A parent renamed from /old to /docs, with <paramref name="children"/> under it.</summary>
    private Guid RenamedParent(params PageDTO[] children)
    {
        var pageId = children.Length > 0 ? children[0].Version.TargetOf(PageModel.ParentRelation)!.Value : Guid.NewGuid();
        var routeId = Guid.NewGuid();
        var page = Page(pageId, routeIds: [routeId]);
        _store.GetCurrentDraftAsync(pageId, Arg.Any<CancellationToken>()).Returns(page);
        _store.GetAllCurrentDraftsAsync(Arg.Any<CancellationToken>()).Returns([page, .. children]);
        _routeStore.GetCurrentDraftAsync(routeId, Arg.Any<CancellationToken>()).Returns(Route(routeId, RouteMode.Derived));
        var renamed = new CMSRouteDTO { Pattern = "/docs", RouteNodeId = routeId, OwningContentNodeId = pageId };
        _routeService.GetByOwningContentAsync(pageId, Arg.Any<CancellationToken>())
            .Returns(new List<CMSRouteDTO> { new() { Pattern = "/old", RouteNodeId = routeId, OwningContentNodeId = pageId } }, new List<CMSRouteDTO> { renamed });
        return pageId;
    }

    /// <summary>A child page whose published version has <paramref name="publishedSlug"/>, its draft <paramref name="draftSlug"/>.</summary>
    private PageDTO LiveChild(Guid parentId, string draftSlug, string? publishedSlug, out Guid routeId, RouteMode mode = RouteMode.Derived)
    {
        var childId = Guid.NewGuid();
        routeId = Guid.NewGuid();
        var draft = Page(childId, parentId, draftSlug, routeIds: [routeId]);
        var versions = new List<PageDTO> { draft };
        if (publishedSlug != null)
        {
            var live = Page(childId, parentId, publishedSlug, routeIds: [routeId]);
            live.Version.State = ContentVersionState.Published;
            live.Version.IsCurrentDraft = false;
            versions.Add(live);
        }
        _store.GetAllVersionsAsync(childId, Arg.Any<CancellationToken>()).Returns(versions);
        _routeStore.GetAllVersionsAsync(routeId, Arg.Any<CancellationToken>())
            .Returns(new List<RouteDTO> { Route(routeId, mode, "/explicit") });
        var id = routeId;
        _routeService.GetByOwningContentAsync(childId, Arg.Any<CancellationToken>())
            .Returns(new List<CMSRouteDTO> { new() { Pattern = "/old/" + (publishedSlug ?? draftSlug), RouteNodeId = id } });
        return draft;
    }

    [Test]
    public async Task Publish_Rename_ReprojectsOnlyLiveChildren_FromTheirPublishedSlug()
    {
        var parentId = Guid.NewGuid();
        var neverPublished = LiveChild(parentId, "draft-only", null, out var neverRoute);
        var live = LiveChild(parentId, "renamed-in-draft", "intro", out var liveRoute);
        RenamedParent(neverPublished, live);

        var result = await _model.PublishPageAsync(parentId);

        Assert.Multiple(() =>
        {
            Assert.That(result.Success, Is.True);
            Assert.That(result.DescendantsUpdated, Is.EqualTo(1));
        });
        await _routeService.Received(1).UpsertAsync(
            Arg.Is<CMSRouteDTO>(r => r.Pattern == "/docs/intro" && r.RouteNodeId == liveRoute), Arg.Any<CancellationToken>());
        await _routeService.DidNotReceive().UpsertAsync(
            Arg.Is<CMSRouteDTO>(r => r.RouteNodeId == neverRoute), Arg.Any<CancellationToken>());
        await _routeService.DidNotReceive().UpsertAsync(
            Arg.Is<CMSRouteDTO>(r => r.Pattern.Contains("renamed-in-draft")), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Publish_Rename_SkipsExplicitAndMissingRouteVersions_AndChildrenWithoutRoutes()
    {
        var parentId = Guid.NewGuid();
        var explicitChild = LiveChild(parentId, "a", "a", out var explicitRoute, RouteMode.Explicit);
        var noVersionChild = LiveChild(parentId, "b", "b", out var noVersionRoute);
        _routeStore.GetAllVersionsAsync(noVersionRoute, Arg.Any<CancellationToken>()).Returns((List<RouteDTO>)null!);
        var routeless = LiveChild(parentId, "c", "c", out _);
        _store.GetAllVersionsAsync(routeless.Version.Node.Id, Arg.Any<CancellationToken>())
            .Returns(new List<PageDTO> { Published(Page(routeless.Version.Node.Id, parentId, "c")) });
        RenamedParent(explicitChild, noVersionChild, routeless);

        var result = await _model.PublishPageAsync(parentId);

        Assert.Multiple(() =>
        {
            Assert.That(result.Success, Is.True);
            Assert.That(result.DescendantsUpdated, Is.EqualTo(0));
        });
        await _routeService.DidNotReceive().UpsertAsync(
            Arg.Is<CMSRouteDTO>(r => r.RouteNodeId == explicitRoute || r.RouteNodeId == noVersionRoute), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Publish_DefaultRename_RebuildsATranslatedChildsRowFromAnUntranslatedRouteItem()
    {
        var pageId = Guid.NewGuid();
        var routeId = Guid.NewGuid();
        var childId = Guid.NewGuid();
        var childRouteId = Guid.NewGuid();

        var page = Published(Page(pageId, routeIds: [routeId]));
        var childDraft = Page(childId, pageId, "intro", routeIds: [childRouteId]);
        var childLive = Published(Page(childId, pageId, "intro", routeIds: [childRouteId]));
        childLive.Version.IsCurrentDraft = false;
        var childFr = Published(Page(childId, pageId, "actualite", routeIds: [childRouteId]));
        childFr.Version.Culture = "fr";
        childFr.Version.IsCurrentDraft = false;

        _store.GetCurrentDraftAsync(pageId, Arg.Any<CancellationToken>()).Returns(page);
        _store.GetAllCurrentDraftsAsync(Arg.Any<CancellationToken>()).Returns([page, childDraft]);
        _routeStore.GetCurrentDraftAsync(routeId, Arg.Any<CancellationToken>()).Returns(Route(routeId, RouteMode.Derived));
        _store.GetAllVersionsAsync(childId, Arg.Any<CancellationToken>()).Returns([childLive, childFr]);
        // The child's route item was never translated: its French row derives from the translated slug.
        _routeStore.GetAllVersionsAsync(childRouteId, Arg.Any<CancellationToken>())
            .Returns([Route(childRouteId, RouteMode.Derived)]);

        var pageCalls = 0;
        _routeService.GetByOwningContentAsync(pageId, Arg.Any<CancellationToken>())
            .Returns(_ => new List<CMSRouteDTO>
            {
                new() { Pattern = ++pageCalls == 1 ? "/news" : "/press", RouteNodeId = routeId, OwningContentNodeId = pageId }
            });
        _routeService.GetByOwningContentAsync(childId, Arg.Any<CancellationToken>())
            .Returns(
            [
                new() { Pattern = "/news/intro", RouteNodeId = childRouteId, Culture = string.Empty },
                new() { Pattern = "/news/actualite", RouteNodeId = childRouteId, Culture = "fr" }
            ]);

        var model = new PageModel(_store, TestSupport.CreateMapper(), RegistrySubstitutes.PageControllers(), _routeRegistration, _routeService, _zones, _history, _routeStore, _transaction, _routeRegistry, new ContentWriteServices(Substitute.For<IChangeSetScope>(), TestSupport.AcceptingBinder(), TestSupport.PassThroughDeletes()), new ContentVariantScope(), SiteWithCultures(string.Empty, "fr"));

        var result = await model.PublishPageAsync(pageId);

        Assert.That(result.Success, Is.True);
        await _routeService.Received(1).UpsertAsync(
            Arg.Is<CMSRouteDTO>(r => r.Culture == "fr" && r.Pattern == "/press/actualite"), Arg.Any<CancellationToken>());
    }

    private static PageDTO Published(PageDTO page)
    {
        page.Version.State = ContentVersionState.Published;
        return page;
    }

    [Test]
    public async Task Publish_Rename_ChildCollides_RollsBackTheWholePublish()
    {
        var parentId = Guid.NewGuid();
        var first = LiveChild(parentId, "x", "x", out _);
        var second = LiveChild(parentId, "y", "y", out _);
        RenamedParent(first, second);
        _routeService.UpsertAsync(Arg.Is<CMSRouteDTO>(r => r.Pattern == "/docs/x"), Arg.Any<CancellationToken>())
            .Returns((false, "This route pattern is already in use by another content item.", (CMSRouteDTO?)null));
        var outcomes = CaptureTransactionOutcomes();

        var result = await _model.PublishPageAsync(parentId);

        Assert.Multiple(() =>
        {
            Assert.That(result.Success, Is.False);
            Assert.That(result.ErrorMessage, Is.EqualTo(
                "The publish was rolled back: the child URL '/docs/x' could not be moved. This route pattern is already in use by another content item."));
            Assert.That(outcomes, Is.EqualTo(new[] { false }));
        });
        await _zones.DidNotReceiveWithAnyArgs().PublishPageZonesAsync(default, default);
    }

    [Test]
    public async Task Publish_ChildOfAParentWithDerivedAndExplicitRoutes_UsesTheDerivedPrefix()
    {
        var parentId = Guid.NewGuid();
        var pageId = Guid.NewGuid();
        var routeId = Guid.NewGuid();
        _store.GetCurrentDraftAsync(pageId, Arg.Any<CancellationToken>()).Returns(Page(pageId, parentId, "team", routeIds: [routeId]));
        _routeStore.GetCurrentDraftAsync(routeId, Arg.Any<CancellationToken>()).Returns(Route(routeId, RouteMode.Derived));
        // The explicit alias comes first and has the lower order: only the Derived marker picks /about.
        _routeService.GetByOwningContentAsync(parentId, Arg.Any<CancellationToken>()).Returns(new List<CMSRouteDTO>
        {
            new() { Pattern = "/company", Order = -1, RouteNodeId = Guid.NewGuid(), DataTokensJson = "{\"RouteContentType\":\"Page\",\"RouteMode\":\"Explicit\"}" },
            new() { Pattern = "/about", Order = 5, RouteNodeId = Guid.NewGuid(), DataTokensJson = "{\"RouteContentType\":\"Page\",\"RouteMode\":\"Derived\"}" }
        });

        var result = await _model.PublishPageAsync(pageId);

        Assert.That(result.Success, Is.True);
        await _routeService.Received(1).UpsertAsync(
            Arg.Is<CMSRouteDTO>(r => r.Pattern == "/about/team" && r.DataTokensJson.Contains("\"RouteMode\":\"Derived\"")),
            Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Publish_ParentWithOnlyExplicitRoutes_UsesTheLowestOrderThenPattern()
    {
        var parentId = Guid.NewGuid();
        var pageId = Guid.NewGuid();
        var routeId = Guid.NewGuid();
        _store.GetCurrentDraftAsync(pageId, Arg.Any<CancellationToken>()).Returns(Page(pageId, parentId, "team", routeIds: [routeId]));
        _routeStore.GetCurrentDraftAsync(routeId, Arg.Any<CancellationToken>()).Returns(Route(routeId, RouteMode.Derived));
        _routeService.GetByOwningContentAsync(parentId, Arg.Any<CancellationToken>()).Returns(new List<CMSRouteDTO>
        {
            new() { Pattern = "/z", Order = 1, RouteNodeId = Guid.NewGuid() , DataTokensJson = "{}" },
            new() { Pattern = "/b", Order = 0, RouteNodeId = Guid.NewGuid(), DataTokensJson = "{}" },
            new() { Pattern = "/a", Order = 0, RouteNodeId = Guid.NewGuid(), DataTokensJson = "{}" }
        });

        await _model.PublishPageAsync(pageId);

        await _routeService.Received(1).UpsertAsync(Arg.Is<CMSRouteDTO>(r => r.Pattern == "/a/team"), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task SavePage_WithAnotherPagesRoute_IsRefused()
    {
        var pageId = Guid.NewGuid();
        var ownRoute = Guid.NewGuid();
        var foreignRoute = Guid.NewGuid();
        _store.FindCurrentDraftsRelatedAsync(PageModel.RouteRelation, ownRoute, Arg.Any<CancellationToken>())
            .Returns(new List<PageDTO> { Page(pageId) });
        _store.FindCurrentDraftsRelatedAsync(PageModel.RouteRelation, foreignRoute, Arg.Any<CancellationToken>())
            .Returns(new List<PageDTO> { Page(Guid.NewGuid()) });
        _store.SaveDraftAsync(Arg.Any<PageDTO>(), Arg.Any<int?>(), Arg.Any<CancellationToken>())
            .Returns(new ContentWriteResult(true, NodeId: pageId));
        var model = new PageModel(_store, TestSupport.CreateMapper(), ControllerRegistry(), _routeRegistration, _routeService, _zones, _history, _routeStore, _transaction, _routeRegistry, new ContentWriteServices(Substitute.For<IChangeSetScope>(), TestSupport.AcceptingBinder(), TestSupport.PassThroughDeletes()));

        var own = await model.SaveUpsertAsync(new PageUpsertViewModel
            { NodeId = pageId, Title = "Docs", ControllerName = "GenericPage", RouteIds = [ownRoute, Guid.NewGuid()] });
        var foreign = await model.SaveUpsertAsync(new PageUpsertViewModel
            { NodeId = pageId, Title = "Docs", ControllerName = "GenericPage", RouteIds = [ownRoute, foreignRoute] });

        Assert.Multiple(() =>
        {
            Assert.That(own.Success, Is.True);
            Assert.That(foreign.Success, Is.False);
            Assert.That(foreign.ErrorField, Is.EqualTo(nameof(PageUpsertViewModel.RouteIds)));
            Assert.That(foreign.ErrorMessage, Is.EqualTo("Routes: a selected route belongs to another page."));
        });
    }

    public sealed class FaqPageConfig
    {
        [ContentRelation("faqs")]
        public Guid? FaqId { get; set; }
    }

    [Test]
    public async Task GetUpsertViewModel_HydratesPageConfigRelationsIntoTheJson()
    {
        var pageId = Guid.NewGuid();
        var faq = Guid.NewGuid();
        var page = Page(pageId);
        page.ConfigurationJson = "{\"heading\":\"Hi\"}";
        page.Version.Relations.Add(new ContentRelation { Name = "config.FaqId", TargetNodeId = faq, Kind = RelationKind.Reference });
        _store.GetCurrentDraftAsync(pageId, Arg.Any<CancellationToken>()).Returns(page);
        var controllers = RegistrySubstitutes.PageControllers();
        controllers.GetByName("GenericPage").Returns(new PageControllerInfo { Name = "GenericPage", ConfigurationType = typeof(FaqPageConfig) });
        var model = new PageModel(_store, TestSupport.CreateMapper(), controllers, _routeRegistration, _routeService, _zones, _history, _routeStore, _transaction, _routeRegistry, new ContentWriteServices(Substitute.For<IChangeSetScope>(), TestSupport.AcceptingBinder(), TestSupport.PassThroughDeletes()));

        var vm = (PageUpsertViewModel)(await model.GetUpsertViewModelAsync(pageId, new QueryCollection()))!;

        Assert.That(vm.ConfigurationJson, Does.Contain(faq.ToString()).And.Contain("\"heading\":\"Hi\""));
    }

    private static ISiteContext SiteWithCultures(params string[] cultures)
    {
        var site = Substitute.For<ISiteContext>();
        site.Cultures.Returns(cultures
            .Select((c, i) => new SiteCultureInfo(c, i == 0, i))
            .ToList());
        return site;
    }

    private static ContentZoneItemDTO ZoneItem()
        => new()
        {
            ComponentName = "Article",
            IsActive = true,
            Version = new ContentVersion { Node = new ContentNode { Id = Guid.NewGuid() } }
        };

    private static RouteDTO FrRoute(Guid id)
    {
        var route = Route(id, RouteMode.Derived);
        route.Version.Culture = "fr";
        return route;
    }

    /// <summary>
    /// A page live in the default language and, at its own URL, in French, with a model whose tree reads answer per language:
    /// <paramref name="live"/> and <paramref name="removed"/> are what the French page shows and does not.
    /// </summary>
    private (PageModel Model, Guid Page, List<(Guid Item, string Culture)> Registered) FrenchPage(
        ContentZoneItemDTO[] live, ContentZoneItemDTO[] removed, IContentVariantScope? scope = null, params string[] enabled)
    {
        var (pageId, routeId) = (Guid.NewGuid(), Guid.NewGuid());
        var page = Published(Page(pageId, routeIds: [routeId]));
        _store.GetCurrentDraftAsync(pageId, Arg.Any<CancellationToken>()).Returns(page);
        _store.GetAllCurrentDraftsAsync(Arg.Any<CancellationToken>()).Returns([page]);
        _routeStore.GetCurrentDraftAsync(routeId, Arg.Any<CancellationToken>()).Returns(Route(routeId, RouteMode.Derived));
        _routeService.GetByOwningContentAsync(pageId, Arg.Any<CancellationToken>()).Returns(
        [
            new() { Pattern = "/news", RouteNodeId = routeId, OwningContentNodeId = pageId },
            new() { Pattern = "/nouvelles", RouteNodeId = Guid.NewGuid(), OwningContentNodeId = pageId, Culture = "fr" },
            new() { Pattern = "/noticias", RouteNodeId = Guid.NewGuid(), OwningContentNodeId = pageId, Culture = "es" }
        ]);
        var variants = scope ?? new ContentVariantScope();
        _zones.GetLiveTreeItemsForPageAsync(pageId, Arg.Any<CancellationToken>())
            .Returns(_ => variants.Current.Culture == "fr" ? new PageTreeLiveItems(live, removed) : new PageTreeLiveItems([], []));
        var registered = new List<(Guid, string)>();
        _routeRegistration.TryRegisterWidgetRoutesAsync(
                Arg.Any<string>(), Arg.Any<Guid>(), Arg.Any<Guid?>(), Arg.Any<bool>(), Arg.Any<string?>(), Arg.Any<CancellationToken>())
            .Returns(c =>
            {
                registered.Add((c.ArgAt<Guid>(1), variants.Current.Culture));
                return (true, null);
            });
        var model = new PageModel(_store, TestSupport.CreateMapper(), RegistrySubstitutes.PageControllers(), _routeRegistration, _routeService, _zones, _history, _routeStore, _transaction, _routeRegistry, new ContentWriteServices(Substitute.For<IChangeSetScope>(), TestSupport.AcceptingBinder(), TestSupport.PassThroughDeletes()), variants,
            SiteWithCultures(enabled.Length == 0 ? [string.Empty, "fr"] : enabled));
        return (model, pageId, registered);
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task ADefaultPublish_GivesTheTranslatedPageTheRoutesOfTheDefaultWidgetsItShows(bool wholePage)
    {
        var (published, missing, present, own, gone) = (ZoneItem(), ZoneItem(), ZoneItem(), ZoneItem(), ZoneItem());
        own.Version.Culture = "fr";
        foreach (var item in new[] { published, present })
            _routeService.GetByOwningContentAsync(item.Version.Node.Id, Arg.Any<CancellationToken>())
                .Returns([new() { Pattern = "/nouvelles/{slug}", Culture = "fr" }]);
        var (model, page, registered) = FrenchPage([published, missing, present, own], [gone]);
        var zones = new PageZonePublishResult([published], []);
        _zones.PublishPageZonesAsync(page, Arg.Any<CancellationToken>()).Returns(zones);
        _zones.PublishPageZoneItemsAsync(page, Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>()).Returns(zones);

        var succeeded = wholePage
            ? (await model.PublishPageAsync(page)).Success
            : (await model.PublishZoneItemsAsync(page, [published.Version.Node.Id])).Errors.Count == 0;

        Assert.That(succeeded, Is.True);
        Assert.That(registered.Where(r => r.Culture == "fr").Select(r => r.Item),
            Is.EqualTo(new[] { published.Version.Node.Id, missing.Version.Node.Id }), "changed, or without a route there; never its own version");
        Assert.That(registered.Any(r => r.Culture == "es"), Is.False, "a language the site does not have");
        await _routeService.Received(1).DeleteByOwningContentsInCultureAsync(
            Arg.Is<IReadOnlyCollection<Guid>>(ids => ids.SequenceEqual(new[] { gone.Version.Node.Id })), "fr", Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task ADefaultPublish_ReportsATranslatedWidgetRouteThatFails()
    {
        var item = ZoneItem();
        var (model, page, _) = FrenchPage([item, ZoneItem()], []);
        _zones.PublishPageZoneItemsAsync(page, Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(new PageZonePublishResult([], []));
        _routeRegistration.TryRegisterWidgetRoutesAsync(
                Arg.Any<string>(), Arg.Any<Guid>(), Arg.Any<Guid?>(), Arg.Any<bool>(), Arg.Any<string?>(), Arg.Any<CancellationToken>())
            .Returns((false, "Taken."), (false, null));

        var result = await model.PublishZoneItemsAsync(page, [item.Version.Node.Id]);

        Assert.That(result.Errors, Is.EqualTo(new[] { "Taken.", "Failed to register routes for widget 'Article'." }));
    }

    [Test]
    public async Task ATranslationsOwnPublish_LeavesTheOtherLanguagesAlone()
    {
        var scope = new ContentVariantScope();
        var (model, page, registered) = FrenchPage([ZoneItem()], [], scope, string.Empty, "fr", "es");
        _zones.PublishPageZoneItemsAsync(page, Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(new PageZonePublishResult([], []));

        using (scope.Use(new ContentVariant("es", string.Empty)))
            await model.PublishZoneItemsAsync(page, []);

        Assert.That(registered, Is.Empty);
    }

    [Test]
    public async Task Publish_DefaultRename_RebuildsFallbackCultureDescendantRowsAndWidgets()
    {
        var pageId = Guid.NewGuid();
        var routeId = Guid.NewGuid();
        var childId = Guid.NewGuid();
        var childRouteId = Guid.NewGuid();
        var childFrRouteId = Guid.NewGuid();

        var page = Published(Page(pageId, routeIds: [routeId]));
        var childDraft = Page(childId, pageId, "intro", routeIds: [childRouteId]);
        var childLive = Published(Page(childId, pageId, "intro", routeIds: [childRouteId]));
        childLive.Version.IsCurrentDraft = false;
        var childFr = Published(Page(childId, pageId, "actualite", routeIds: [childFrRouteId]));
        childFr.Version.Culture = "fr";
        childFr.Version.IsCurrentDraft = false;

        _store.GetCurrentDraftAsync(pageId, Arg.Any<CancellationToken>()).Returns(page);
        _store.GetAllCurrentDraftsAsync(Arg.Any<CancellationToken>()).Returns([page, childDraft]);
        _routeStore.GetCurrentDraftAsync(routeId, Arg.Any<CancellationToken>()).Returns(Route(routeId, RouteMode.Derived));
        _routeStore.GetCurrentDraftAsync(childRouteId, Arg.Any<CancellationToken>()).Returns(Route(childRouteId, RouteMode.Derived));
        _store.GetAllVersionsAsync(childId, Arg.Any<CancellationToken>()).Returns([childLive, childFr]);
        _routeStore.GetAllVersionsAsync(childRouteId, Arg.Any<CancellationToken>())
            .Returns([Route(childRouteId, RouteMode.Derived)]);
        _routeStore.GetAllVersionsAsync(childFrRouteId, Arg.Any<CancellationToken>()).Returns([FrRoute(childFrRouteId)]);

        // The parent's default URL moves /news -> /press and has no French row, so the child's French prefix follows it.
        var pageCalls = 0;
        _routeService.GetByOwningContentAsync(pageId, Arg.Any<CancellationToken>())
            .Returns(_ => new List<CMSRouteDTO>
            {
                new() { Pattern = ++pageCalls == 1 ? "/news" : "/press", RouteNodeId = routeId, OwningContentNodeId = pageId }
            });
        _routeService.GetByOwningContentAsync(childId, Arg.Any<CancellationToken>())
            .Returns(
            [
                new() { Pattern = "/news/intro", RouteNodeId = childRouteId, Culture = string.Empty },
                new() { Pattern = "/news/actualite", RouteNodeId = childFrRouteId, Culture = "fr" }
            ]);

        // One widget already has a French row, one has not: only the translated one is re-derived.
        var translated = ZoneItem();
        var untranslated = ZoneItem();
        _zones.GetLiveTreeItemsForPageAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(new PageTreeLiveItems([translated, untranslated], []));
        _routeService.GetByOwningContentAsync(translated.Version.Node.Id, Arg.Any<CancellationToken>())
            .Returns([new() { Pattern = "/news/translated", Culture = "fr" }]);
        _routeService.GetByOwningContentAsync(untranslated.Version.Node.Id, Arg.Any<CancellationToken>())
            .Returns([new() { Pattern = "/news/untranslated", Culture = string.Empty }]);
        _routeRegistration.TryRegisterWidgetRoutesAsync(
                Arg.Any<string>(), Arg.Any<Guid>(), Arg.Any<Guid?>(), Arg.Any<bool>(), Arg.Any<string?>(), Arg.Any<CancellationToken>())
            .Returns((true, null));

        var model = new PageModel(_store, TestSupport.CreateMapper(), RegistrySubstitutes.PageControllers(), _routeRegistration, _routeService, _zones, _history, _routeStore, _transaction, _routeRegistry, new ContentWriteServices(Substitute.For<IChangeSetScope>(), TestSupport.AcceptingBinder(), TestSupport.PassThroughDeletes()), new ContentVariantScope(), SiteWithCultures(string.Empty, "fr"));

        var result = await model.PublishPageAsync(pageId);

        Assert.That(result.Success, Is.True);
        await _routeService.Received(1).UpsertAsync(
            Arg.Is<CMSRouteDTO>(r => r.Culture == "fr" && r.Pattern == "/press/actualite"), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Publish_DefaultRename_OnlyRebuildsCulturesThatFellBackToTheDefaultUrl()
    {
        var pageId = Guid.NewGuid();
        var routeId = Guid.NewGuid();
        var translatedId = Guid.NewGuid();
        var translatedRouteId = Guid.NewGuid();
        var translatedFrRouteId = Guid.NewGuid();
        var plainId = Guid.NewGuid();
        var plainRouteId = Guid.NewGuid();

        var page = Published(Page(pageId, routeIds: [routeId]));
        // The page itself has a French row: its French URL did not move, so a translated child under it is untouched.
        var translatedDraft = Page(translatedId, pageId, "fr-child", routeIds: [translatedRouteId]);
        var translatedLive = Published(Page(translatedId, pageId, "fr-child", routeIds: [translatedRouteId]));
        translatedLive.Version.IsCurrentDraft = false;
        var translatedFr = Published(Page(translatedId, pageId, "fr-child", routeIds: [translatedFrRouteId]));
        translatedFr.Version.Culture = "fr";
        translatedFr.Version.IsCurrentDraft = false;
        // An untranslated child whose default URL moved needs no row write, but is reported for widget re-derivation.
        var plainDraft = Page(plainId, pageId, "plain", routeIds: [plainRouteId]);
        var plainLive = Published(Page(plainId, pageId, "plain", routeIds: [plainRouteId]));
        plainLive.Version.IsCurrentDraft = false;

        _store.GetCurrentDraftAsync(pageId, Arg.Any<CancellationToken>()).Returns(page);
        _store.GetAllCurrentDraftsAsync(Arg.Any<CancellationToken>()).Returns([page, translatedDraft, plainDraft]);
        _routeStore.GetCurrentDraftAsync(routeId, Arg.Any<CancellationToken>()).Returns(Route(routeId, RouteMode.Derived));
        _routeStore.GetCurrentDraftAsync(translatedRouteId, Arg.Any<CancellationToken>()).Returns(Route(translatedRouteId, RouteMode.Derived));
        _routeStore.GetCurrentDraftAsync(plainRouteId, Arg.Any<CancellationToken>()).Returns(Route(plainRouteId, RouteMode.Derived));
        _store.GetAllVersionsAsync(translatedId, Arg.Any<CancellationToken>()).Returns([translatedLive, translatedFr]);
        _store.GetAllVersionsAsync(plainId, Arg.Any<CancellationToken>()).Returns([plainLive]);
        _routeStore.GetAllVersionsAsync(translatedRouteId, Arg.Any<CancellationToken>())
            .Returns([Route(translatedRouteId, RouteMode.Derived)]);
        _routeStore.GetAllVersionsAsync(translatedFrRouteId, Arg.Any<CancellationToken>()).Returns([FrRoute(translatedFrRouteId)]);
        _routeStore.GetAllVersionsAsync(plainRouteId, Arg.Any<CancellationToken>())
            .Returns([Route(plainRouteId, RouteMode.Derived)]);

        var pageCalls = 0;
        _routeService.GetByOwningContentAsync(pageId, Arg.Any<CancellationToken>())
            .Returns(_ =>
            {
                var pattern = ++pageCalls == 1 ? "/news" : "/press";
                return new List<CMSRouteDTO>
                {
                    new() { Pattern = pattern, RouteNodeId = routeId, OwningContentNodeId = pageId, Culture = string.Empty },
                    // The page is translated, so its own French URL stays.
                    new() { Pattern = "/nouvelles", RouteNodeId = Guid.NewGuid(), OwningContentNodeId = pageId, Culture = "fr" }
                };
            });
        _routeService.GetByOwningContentAsync(translatedId, Arg.Any<CancellationToken>())
            .Returns(
            [
                new() { Pattern = "/news/fr-child", RouteNodeId = translatedRouteId, Culture = string.Empty },
                new() { Pattern = "/nouvelles/fr-child", RouteNodeId = translatedFrRouteId, Culture = "fr" }
            ]);
        _routeService.GetByOwningContentAsync(plainId, Arg.Any<CancellationToken>())
            .Returns([new() { Pattern = "/news/plain", RouteNodeId = plainRouteId, Culture = string.Empty }]);

        var model = new PageModel(_store, TestSupport.CreateMapper(), RegistrySubstitutes.PageControllers(), _routeRegistration, _routeService, _zones, _history, _routeStore, _transaction, _routeRegistry, new ContentWriteServices(Substitute.For<IChangeSetScope>(), TestSupport.AcceptingBinder(), TestSupport.PassThroughDeletes()), new ContentVariantScope(), SiteWithCultures(string.Empty, "fr"));

        var result = await model.PublishPageAsync(pageId);

        Assert.That(result.Success, Is.True);
        // The translated child's French row is left alone (its parent has its own French URL).
        await _routeService.DidNotReceive().UpsertAsync(
            Arg.Is<CMSRouteDTO>(r => r.Culture == "fr" && r.RouteNodeId == translatedFrRouteId), Arg.Any<CancellationToken>());
        // No French row is created for the untranslated child.
        await _routeService.DidNotReceive().UpsertAsync(
            Arg.Is<CMSRouteDTO>(r => r.Culture == "fr" && r.RouteNodeId == plainRouteId), Arg.Any<CancellationToken>());
    }

    private static IPageControllerRegistry ControllerRegistry()
    {
        var registry = RegistrySubstitutes.PageControllers();
        registry.GetByName(Arg.Any<string>()).Returns(new PageControllerInfo
        {
            Name = "GenericPage",
            ControllerType = typeof(object)
        });
        registry.ValidateConfiguration(Arg.Any<string>(), Arg.Any<string>()).Returns(new List<string>());
        return registry;
    }
}
