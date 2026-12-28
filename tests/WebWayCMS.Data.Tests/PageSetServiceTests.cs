using Microsoft.EntityFrameworkCore;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.Lifecycle;
using WebWayCMS.Data.Services.PageSets;
using WebWayCMS.Data.Services.Permissions;
using WebWayCMS.Data.Tests.Lifecycle;

namespace WebWayCMS.Data.Tests;

/// <summary>A page set (a page or page layout with its widgets) without any page history installed.</summary>
[TestFixture]
public class PageSetServiceTests
{
    private CmsDbContext _context = null!;
    private ChangeSetScope _scope = null!;
    private ContentStore<PageDTO> _pages = null!;
    private ContentStore<PageLayoutDTO> _layouts = null!;
    private ContentStore<ContentZoneItemDTO> _items = null!;
    private PageZoneTree _tree = null!;
    private IPageSetRecorder _recorder = null!;

    [SetUp]
    public void SetUp()
    {
        _context = TestContexts.Cms(TestContexts.NewDb());
        var user = new DefaultContentUserContext();
        var read = new TestReadContext(ContentReadMode.Published);
        _scope = new ChangeSetScope(_context, user);
        _pages = new ContentStore<PageDTO>(_context, read, _scope, user, "pages");
        _layouts = new ContentStore<PageLayoutDTO>(_context, read, _scope, user, "pagelayouts");
        _items = new ContentStore<ContentZoneItemDTO>(_context, read, _scope, user, "contentzoneitems");
        _tree = new PageZoneTree(_context);
        _recorder = Substitute.For<IPageSetRecorder>();
    }

    [TearDown]
    public void TearDown() => _context.Dispose();

    private PageSetService NewService(bool layouts = true)
        => new(_context, _pages, _items, _tree, _recorder, _scope, new CmsTransaction(_context), layouts ? _layouts : null);

    private static ContentVersion Version(string title) => new() { Title = title, Slug = title.ToLowerInvariant(), Node = new ContentNode() };

    private async Task<Guid> LivePageAsync(string title)
    {
        var page = new PageDTO { ControllerName = "GenericPage", Version = Version(title) };
        await _pages.SaveDraftAsync(page, null);
        await _pages.PublishAsync(page.Version.Node.Id);
        return page.Version.Node.Id;
    }

    private async Task<Guid> LiveLayoutAsync(string title)
    {
        var layout = new PageLayoutDTO { ViewName = "_Layout", Version = Version(title) };
        await _layouts.SaveDraftAsync(layout, null);
        await _layouts.PublishAsync(layout.Version.Node.Id);
        return layout.Version.Node.Id;
    }

    [Test]
    public void Constructor_NullDependency_Throws()
    {
        var transaction = new CmsTransaction(_context);
        Assert.Multiple(() =>
        {
            Assert.That(() => new PageSetService(null!, _pages, _items, _tree, _recorder, _scope, transaction), Throws.ArgumentNullException);
            Assert.That(() => new PageSetService(_context, null!, _items, _tree, _recorder, _scope, transaction), Throws.ArgumentNullException);
            Assert.That(() => new PageSetService(_context, _pages, null!, _tree, _recorder, _scope, transaction), Throws.ArgumentNullException);
            Assert.That(() => new PageSetService(_context, _pages, _items, null!, _recorder, _scope, transaction), Throws.ArgumentNullException);
            Assert.That(() => new PageSetService(_context, _pages, _items, _tree, null!, _scope, transaction), Throws.ArgumentNullException);
            Assert.That(() => new PageSetService(_context, _pages, _items, _tree, _recorder, null!, transaction), Throws.ArgumentNullException);
            Assert.That(() => new PageSetService(_context, _pages, _items, _tree, _recorder, _scope, null!), Throws.ArgumentNullException);
            Assert.That(() => NewService().RestoreAsync(null!), Throws.ArgumentNullException);
        });
    }

    [Test]
    public async Task Discard_PutsThePublishedPageBackAsTheDraft()
    {
        var id = await LivePageAsync("Home");
        var draft = (await _pages.GetCurrentDraftAsync(id))!;
        draft.Version.Title = "Changed";
        await _pages.SaveDraftAsync(draft, draft.Version.VersionNumber);
        var service = NewService();
        var pendingBefore = await service.GetPagesWithUnpublishedChangesAsync([id]);

        var result = await service.DiscardUnpublishedChangesAsync(id);

        Assert.That(result.Success, Is.True, result.ErrorMessage);
        Assert.That(pendingBefore, Is.EqualTo(new[] { id }));
        Assert.That((await _pages.GetCurrentDraftAsync(id))!.Version.Title, Is.EqualTo("Home"));
        Assert.That(await service.GetPagesWithUnpublishedChangesAsync([id]), Is.Empty);
    }

    [Test]
    public async Task Discard_WorksForAPageLayout_AndOnlyWithItsStore()
    {
        var id = await LiveLayoutAsync("Wide");
        var draft = (await _layouts.GetCurrentDraftAsync(id))!;
        draft.Version.Title = "Changed";
        await _layouts.SaveDraftAsync(draft, draft.Version.VersionNumber);

        Assert.That(await NewService(layouts: false).GetCurrentStateAsync(id), Is.Null);
        Assert.That((await NewService().DiscardUnpublishedChangesAsync(id)).Success, Is.True);
        Assert.That((await _layouts.GetCurrentDraftAsync(id))!.Version.Title, Is.EqualTo("Wide"));
    }

    [Test]
    public async Task Discard_NothingPublished_IsRefused()
        => Assert.That(await NewService().DiscardUnpublishedChangesAsync(Guid.NewGuid()), Is.EqualTo((false, (string?)IPageSetService.NotPublishedMessage)));

    [Test]
    public async Task StateTokenAndContentHash_FollowTheContent()
    {
        var id = await LivePageAsync("Home");
        var service = NewService();
        var first = (await service.GetCurrentStateAsync(id))!;
        var token = await service.GetDraftStateTokenAsync(id);
        var draft = (await _pages.GetCurrentDraftAsync(id))!;
        await _pages.SaveDraftAsync(draft, draft.Version.VersionNumber);
        var same = (await service.GetCurrentStateAsync(id))!;

        Assert.Multiple(() =>
        {
            Assert.That(PageSetEquality.ContentHash(same.Page, same.Items), Is.EqualTo(PageSetEquality.ContentHash(first.Page, first.Items)));
            Assert.That(PageSetEquality.StateToken(same.Page, same.Items), Is.Not.EqualTo(token), "every save changes the token");
        });
        Assert.That(await service.GetDraftStateTokenAsync(Guid.NewGuid()), Is.Null);
    }

    [Test]
    public async Task Tree_ListsPagesAndLayouts()
    {
        var page = await LivePageAsync("Home");
        var layout = await LiveLayoutAsync("Wide");

        Assert.That(await _tree.Pages().Select(p => p.Version.NodeId).Distinct().ToListAsync(), Is.EqualTo(new[] { page }));
        Assert.That(await _tree.PageLayouts().Select(p => p.Version.NodeId).Distinct().ToListAsync(), Is.EqualTo(new[] { layout }));
    }

    private async Task<(Guid Page, Guid Item)> LivePageWithADraftWidgetAsync()
    {
        var page = await LivePageAsync("Home");
        var zone = Guid.NewGuid();
        await ZoneFixture.SeedAsync(_context, new ZoneAssignment { ContentZoneNodeId = zone, SlotName = "Main", ParentPageNodeId = page });
        var item = new ContentZoneItemDTO { ComponentName = "Layout", IsActive = true, Version = Version("Widget") };
        var saved = await _items.SaveDraftAsync(ZoneRelations.Placed(item, zone, 0), null);
        return (page, saved.NodeId);
    }

    [Test]
    public async Task Discard_TakesAnUnpublishedWidgetOff()
    {
        var (page, item) = await LivePageWithADraftWidgetAsync();

        var result = await NewService().DiscardUnpublishedChangesAsync(page);

        Assert.That(result.Success, Is.True, result.ErrorMessage);
        Assert.That((await _items.GetCurrentDraftAsync(item))!.IsActive, Is.False);
    }

    [Test]
    public async Task Restore_WritesTheGivenState()
    {
        var (page, item) = await LivePageWithADraftWidgetAsync();
        var service = NewService();
        var state = (await service.GetCurrentStateAsync(page))!;
        Assert.That(state.Items, Has.Count.EqualTo(1));

        var result = await service.RestoreAsync(new PageSetRestore(
            state, state.Page, [], q => q, (_, historical, _) => historical, ChangeSetKind.Restore, "Back to no widgets"));

        Assert.That(result.Success, Is.True, result.ErrorMessage);
        Assert.That((await _items.GetCurrentDraftAsync(item))!.IsActive, Is.False);
    }

    [TestCase("contentzoneitems")]
    [TestCase("pages")]
    public async Task Restore_AFieldTheActorMayNotChange_RefusesTheWholeRevert(string refusedType)
    {
        var (page, item) = await LivePageWithADraftWidgetAsync();
        var fields = Substitute.For<IContentFieldGuard>();
        fields.RefusalAsync(default!, default, default, default!, default).ReturnsForAnyArgs((string?)null);
        fields.RefusalAsync(refusedType, Arg.Any<Guid?>(), Arg.Any<object?>(), Arg.Any<object>(), Arg.Any<CancellationToken>())
            .Returns("You are not allowed to change Title.");
        var service = new PageSetService(_context, _pages, _items, _tree, _recorder, _scope, new CmsTransaction(_context), _layouts, fields: fields);
        var state = (await service.GetCurrentStateAsync(page))!;
        var target = (PageDTO)state.Page with { Version = state.Page.Version with { Title = "Renamed" } };

        var result = await service.RestoreAsync(new PageSetRestore(
            state, target, [], q => q, (_, historical, _) => historical, ChangeSetKind.Restore, "Back to no widgets"));

        Assert.That(result, Is.EqualTo((false, (string?)"You are not allowed to change Title.")));
        if (refusedType == "pages")
            await fields.Received(1).RefusalAsync("pages", page, Arg.Any<object?>(), Arg.Any<object>(), Arg.Any<CancellationToken>());
        else
            await fields.Received(1).RefusalAsync("contentzoneitems", item, Arg.Any<object?>(), Arg.Any<object>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Restore_ALayoutsFieldTheActorMayNotChange_RefusesTheRevert()
    {
        var layout = await LiveLayoutAsync("Main");
        var fields = Substitute.For<IContentFieldGuard>();
        fields.RefusalAsync(default!, default, default, default!, default).ReturnsForAnyArgs((string?)null);
        fields.RefusalAsync("pagelayouts", layout, Arg.Any<object?>(), Arg.Any<object>(), Arg.Any<CancellationToken>()).Returns("No.");
        var service = new PageSetService(_context, _pages, _items, _tree, _recorder, _scope, new CmsTransaction(_context), _layouts, fields: fields);
        var state = (await service.GetCurrentStateAsync(layout))!;

        var target = (PageLayoutDTO)state.Page with { Version = state.Page.Version with { Title = "Narrow" } };

        var result = await service.RestoreAsync(new PageSetRestore(
            state, target, [], q => q, (_, historical, _) => historical, ChangeSetKind.Restore, "Renamed"));

        Assert.That(result, Is.EqualTo((false, (string?)"No.")));
    }

    [TestCase(ChangeSetKind.Restore, ContentLifecycleAction.Revert)]
    [TestCase(ChangeSetKind.Discard, ContentLifecycleAction.Discard)]
    public async Task Restore_ChecksEachWidgetItChanges_AndARefusalRefusesTheRestore(ChangeSetKind kind, ContentLifecycleAction action)
    {
        var page = await LivePageAsync("Home");
        var zone = Guid.NewGuid();
        await ZoneFixture.SeedAsync(_context, new ZoneAssignment { ContentZoneNodeId = zone, ParentPageNodeId = page, SlotName = "Main" });
        var widget = ZoneRelations.Placed(new ContentZoneItemDTO
        {
            ComponentName = "ContentBlock", IsActive = true, ComponentPropertiesJson = "{}", Version = Version("Block")
        }, zone, 0);
        await _items.SaveDraftAsync(widget, null);
        var item = widget.Version.Node.Id;
        var lifecycle = new CapturingContentLifecycle { DenyReason = "Not that widget." };
        var service = new PageSetService(_context, _pages, _items, _tree, _recorder, _scope, new CmsTransaction(_context), _layouts, lifecycle);
        var state = (await service.GetCurrentStateAsync(page))!;
        PageSetRestore Restore(List<ContentZoneItemDTO> items)
            => new(state, state.Page, items, q => q, (_, historical, _) => historical, kind, "Back");

        var refused = await service.RestoreAsync(Restore([]));
        var runs = lifecycle.Runs.ToList();
        lifecycle.Runs.Clear();
        var unchanged = await service.RestoreAsync(Restore(state.Items.ToList()));

        Assert.Multiple(() =>
        {
            Assert.That(refused, Is.EqualTo((false, (string?)"Not that widget.")));
            Assert.That(runs.Single().Operation,
                Is.EqualTo(new ContentOperation(action, "contentzoneitems", item, page, ComponentKey: "ContentBlock")));
            Assert.That(unchanged.Success, Is.True, "a widget that stays as it is needs no right");
            Assert.That(lifecycle.Runs, Is.Empty);
        });
    }
}
