using Microsoft.EntityFrameworkCore;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.PageSets;

namespace WebWayCMS.Data.Tests;

[TestFixture]
public class PageHistoryRedactionHookTests
{
    private string _db = null!;
    private CmsDbContext _ctx = null!;
    private IPageHistoryService _history = null!;
    private PageHistory.PageHistoryRedactionHook _hook = null!;
    private readonly Guid _page = Guid.NewGuid();

    [SetUp]
    public void SetUp()
    {
        _db = TestContexts.NewDb();
        _ctx = TestContexts.Cms(_db);
        _history = Substitute.For<IPageHistoryService>();
        _hook = new PageHistory.PageHistoryRedactionHook(_ctx, _history);
    }

    [TearDown]
    public void TearDown() => _ctx.Dispose();

    private static PageDTO Page(Guid nodeId, Guid versionId, string title = "Current") => new()
    {
        VersionId = versionId,
        ControllerName = "GenericPage",
        Version = new ContentVersion { Id = versionId, NodeId = nodeId, Title = title },
    };

    private async Task<PageSetSnapshot> SnapshotAsync(string note, Guid pageVersionId, params Guid[] itemVersionIds)
    {
        var snapshot = new PageSetSnapshot
        {
            Id = Guid.NewGuid(), PageNodeId = _page, PageVersionId = pageVersionId, Note = note, StateHash = "old",
            CreatedUtc = DateTime.UtcNow, Items = itemVersionIds.Select(v => new PageSetSnapshotItem
            {
                ItemNodeId = Guid.NewGuid(), ItemVersionId = v, ZoneNodeId = Guid.NewGuid(), Ordinal = 0,
            }).ToList(),
        };
        _ctx.Set<PageSetSnapshot>().Add(snapshot);
        await _ctx.SaveChangesAsync();
        _ctx.ChangeTracker.Clear();
        return snapshot;
    }

    [Test]
    public void Constructor_NullArguments_Throw()
    {
        Assert.Multiple(() =>
        {
            Assert.That(() => new PageHistory.PageHistoryRedactionHook(null!, _history), Throws.ArgumentNullException);
            Assert.That(() => new PageHistory.PageHistoryRedactionHook(_ctx, null!), Throws.ArgumentNullException);
        });
    }

    [Test]
    public async Task RedactAsync_UpdatesNoteAndHash_ForPageAndCapturedItemSnapshots()
    {
        var pageVersion = Guid.NewGuid();
        var itemVersion = Guid.NewGuid();
        var byPage = await SnapshotAsync("Edited by John", pageVersion);
        var byItem = await SnapshotAsync("Item John", Guid.NewGuid(), itemVersion);
        var page = Page(_page, pageVersion);
        var items = new List<ContentZoneItemDTO>();
        _history.GetSnapshotStateAsync(byPage.Id, Arg.Any<CancellationToken>()).Returns(new PageSetState(page, items));
        _history.GetSnapshotStateAsync(byItem.Id, Arg.Any<CancellationToken>()).Returns(new PageSetState(page, items));

        await _hook.RedactAsync(_page, [pageVersion, itemVersion], "John", "Anon");
        await _ctx.SaveChangesAsync();
        _ctx.ChangeTracker.Clear();
        var first = await _ctx.Set<PageSetSnapshot>().FirstAsync(s => s.Id == byPage.Id);
        var second = await _ctx.Set<PageSetSnapshot>().FirstAsync(s => s.Id == byItem.Id);
        Assert.Multiple(() =>
        {
            Assert.That(first.Note, Is.EqualTo("Edited by Anon"));
            Assert.That(second.Note, Is.EqualTo("Item Anon"));
            Assert.That(first.StateHash, Is.EqualTo(PageSetEquality.ContentHash(page, items)));
            Assert.That(second.StateHash, Is.EqualTo(PageSetEquality.ContentHash(page, items)));
        });
    }

    [Test]
    public async Task RedactAsync_NoVersions_Returns()
    {
        await _hook.RedactAsync(_page, [], "John", "Anon");
        await _history.DidNotReceiveWithAnyArgs().GetSnapshotStateAsync(default, default);
    }

    [Test]
    public async Task RedactAsync_MissingState_NullNoteAndTruncation_AreHandled()
    {
        var version = Guid.NewGuid();
        var missingState = await SnapshotAsync("", version);
        var longNote = await SnapshotAsync("John " + new string('x', 600), Guid.NewGuid(), version);
        _history.GetSnapshotStateAsync(missingState.Id, Arg.Any<CancellationToken>()).Returns((PageSetState?)null);
        _history.GetSnapshotStateAsync(longNote.Id, Arg.Any<CancellationToken>()).Returns((PageSetState?)null);

        await _hook.RedactAsync(_page, [version], "John", "Anon");
        await _ctx.SaveChangesAsync();
        _ctx.ChangeTracker.Clear();
        var first = await _ctx.Set<PageSetSnapshot>().FirstAsync(s => s.Id == missingState.Id);
        var second = await _ctx.Set<PageSetSnapshot>().FirstAsync(s => s.Id == longNote.Id);
        Assert.Multiple(() =>
        {
            Assert.That(first.StateHash, Is.EqualTo("old"));
            Assert.That(first.Note, Is.EqualTo(""));
            Assert.That(second.Note, Does.StartWith("Anon "));
            Assert.That(second.Note!.Length, Is.LessThanOrEqualTo(500));
        });
    }

    [Test]
    public async Task RedactAsync_SnapshotVanished_Skips()
    {
        var version = Guid.NewGuid();
        var snapshot = await SnapshotAsync("John", version);
        _history.GetSnapshotStateAsync(snapshot.Id, Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                using var other = TestContexts.Cms(_db);
                other.Set<PageSetSnapshot>().Remove(other.Set<PageSetSnapshot>().First(s => s.Id == snapshot.Id));
                other.SaveChanges();
                return Task.FromResult<PageSetState?>(null);
            });

        await _hook.RedactAsync(_page, [version], "John", "Anon");

        using var read = TestContexts.Cms(_db);
        Assert.That(await read.Set<PageSetSnapshot>().AnyAsync(), Is.False);
    }
}
