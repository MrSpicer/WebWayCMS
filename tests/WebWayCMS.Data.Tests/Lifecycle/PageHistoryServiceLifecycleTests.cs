using NUnit.Framework;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.PageSets;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.Lifecycle;

namespace WebWayCMS.Data.Tests.Lifecycle;

/// <summary>A page-history revert or discard runs through the lifecycle gate as an action on the page.</summary>
[TestFixture]
public class PageHistoryServiceLifecycleTests
{
    private const string Denied = "Not today.";

    private CmsDbContext _ctx = null!;
    private CapturingContentLifecycle _lifecycle = null!;
    private PageHistoryService _history = null!;
    private PageSetService _pageSets = null!;
    private ContentStore<PageDTO> _pages = null!;

    [SetUp]
    public void SetUp()
    {
        _ctx = TestContexts.Cms(TestContexts.NewDb());
        _lifecycle = new CapturingContentLifecycle { DenyReason = Denied };
        var user = new DefaultContentUserContext();
        var scope = new ChangeSetScope(_ctx, user);
        var rc = new TestReadContext(ContentReadMode.Published);
        var tree = new PageZoneTree(_ctx);
        _pages = new ContentStore<PageDTO>(_ctx, rc, scope, user, "pages");
        var recorder = new PageHistoryRecorder(_ctx, tree, scope, user);
        _pageSets = new PageSetService(
            _ctx,
            _pages,
            new ContentStore<ContentZoneItemDTO>(_ctx, rc, scope, user, "contentzoneitems"),
            tree,
            new PageSetRecorder([recorder]),
            scope,
            new CmsTransaction(_ctx),
            lifecycle: _lifecycle);
        _history = new PageHistoryService(_ctx, _pages, tree, recorder, _pageSets, lifecycle: _lifecycle);
    }

    [TearDown]
    public void TearDown() => _ctx.Dispose();

    private async Task<Guid> CreatePageAsync()
    {
        var page = new PageDTO { ControllerName = "GenericPage", Version = new ContentVersion { Title = "Home", Node = new ContentNode() } };
        await _pages.SaveDraftAsync(page, null);
        return page.Version.Node.Id;
    }

    [Test]
    public async Task RevertAsync_IsARevertOfThePage_AndDeniedReturnsTheReason()
    {
        var page = await CreatePageAsync();
        var entry = (await _history.RecordDraftAsync(page, "Created"))!;

        var result = await _history.RevertAsync(entry.Id, "token", (_, historical, _) => historical);

        Assert.Multiple(() =>
        {
            Assert.That(result, Is.EqualTo((false, (string?)Denied)));
            Assert.That(_lifecycle.Runs.Single().Operation,
                Is.EqualTo(new ContentOperation(ContentLifecycleAction.Revert, "pages", page)));
        });
    }

    [Test]
    public async Task RevertAsync_UnknownEntry_AsksNothing()
    {
        await _history.RevertAsync(Guid.NewGuid(), "token", (_, historical, _) => historical);

        Assert.That(_lifecycle.Runs, Is.Empty);
    }

    [Test]
    public async Task DiscardUnpublishedChangesAsync_IsADiscardOfThePage_AndDeniedReturnsTheReason()
    {
        var page = await CreatePageAsync();
        var unknown = Guid.NewGuid();

        var result = await _pageSets.DiscardUnpublishedChangesAsync(page);
        await _pageSets.DiscardUnpublishedChangesAsync(unknown);

        Assert.Multiple(() =>
        {
            Assert.That(result, Is.EqualTo((false, (string?)Denied)));
            Assert.That(_lifecycle.Runs.Select(r => r.Operation), Is.EqualTo(new[]
            {
                new ContentOperation(ContentLifecycleAction.Discard, "pages", page),
                new ContentOperation(ContentLifecycleAction.Discard, string.Empty, unknown)
            }));
        });
    }
}
