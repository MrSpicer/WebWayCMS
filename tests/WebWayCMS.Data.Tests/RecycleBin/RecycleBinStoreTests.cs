using Microsoft.EntityFrameworkCore;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.ContentTypes;
using WebWayCMS.Data.Services.Lifecycle;
using WebWayCMS.Data.Services.RecycleBin;

namespace WebWayCMS.Data.Tests.RecycleBin;

[TestFixture]
public class RecycleBinStoreTests
{
    private static readonly Guid Site = Guid.Parse("a0000000-0000-4000-8000-000000000001");

    private string _db = null!;
    private ICMSRouteService _routes = null!;
    private IChangeSetScope _scope = null!;
    private IContentChangeRecorder _recorder = null!;
    private Guid _user;

    [SetUp]
    public void SetUp()
    {
        _db = TestContexts.NewDb();
        _routes = Substitute.For<ICMSRouteService>();
        _scope = Substitute.For<IChangeSetScope>();
        _recorder = Substitute.For<IContentChangeRecorder>();
        _user = Guid.NewGuid();
        _scope.CurrentUserId.Returns(_user);
    }

    private RecycleBinStore Store(CmsDbContext ctx, IContentChangeRecorder? recorder = null)
        => new(ctx, _routes, _scope, Substitute.For<IContentTypeRegistry>(), Substitute.For<IServiceProvider>(), recorder);

    private async Task<Guid> NodeAsync(string type, bool deleted = false, params ContentVersion[] versions)
    {
        await using var ctx = TestContexts.Cms(_db);
        var node = new ContentNode { Id = Guid.NewGuid(), ContentTypeKey = type, SiteId = Site, IsDeleted = deleted };
        ctx.Set<ContentNode>().Add(node);
        var number = 1;
        foreach (var version in versions)
        {
            version.Id = Guid.NewGuid();
            version.NodeId = node.Id;
            version.VersionNumber = number++;
            ctx.Set<ContentVersion>().Add(version);
        }
        await ctx.SaveChangesAsync();
        return node.Id;
    }

    private static ContentVersion Draft(string title, string culture = "") => new() { Title = title, Culture = culture, IsCurrentDraft = true };

    [Test]
    public void Constructor_NullArguments_Throw()
    {
        using var ctx = TestContexts.Cms(_db);
        Assert.Multiple(() =>
        {
            var types = Substitute.For<IContentTypeRegistry>();
            var sp = Substitute.For<IServiceProvider>();
            Assert.That(() => new RecycleBinStore(null!, _routes, _scope, types, sp), Throws.ArgumentNullException);
            Assert.That(() => new RecycleBinStore(ctx, null!, _scope, types, sp), Throws.ArgumentNullException);
            Assert.That(() => new RecycleBinStore(ctx, _routes, null!, types, sp), Throws.ArgumentNullException);
            Assert.That(() => new RecycleBinStore(ctx, _routes, _scope, null!, sp), Throws.ArgumentNullException);
            Assert.That(() => new RecycleBinStore(ctx, _routes, _scope, types, null!), Throws.ArgumentNullException);
            Assert.That(async () => await Store(ctx).GetParentAsync(null!), Throws.ArgumentNullException);
            Assert.That(async () => await Store(ctx).MoveAsync(null!), Throws.ArgumentNullException);
        });
    }

    [Test]
    public async Task MoveAsync_MarksEveryMemberDeleted_AsOneEntry_AndRemovesTheirRoutes()
    {
        var page = await NodeAsync("pages", false, Draft("Fr title", "fr"), Draft("About"));
        var zone = await NodeAsync("contentzones");
        var earlier = await NodeAsync("pages", deleted: true);
        var other = await NodeAsync("pages");
        _scope.Current.Returns(Guid.Empty);

        RecycleBinEntryDTO? entry;
        await using (var ctx = TestContexts.Cms(_db))
            entry = await Store(ctx, _recorder).MoveAsync(
                [new(page, 0), new(zone, 1), new(zone, 1), new(earlier, 1)]);

        await using var check = TestContexts.Cms(_db);
        var stored = await check.Set<RecycleBinEntryDTO>().Include(e => e.Members).SingleAsync();
        Assert.Multiple(async () =>
        {
            Assert.That(entry, Is.Not.Null);
            Assert.That((stored.NodeId, stored.SiteId, stored.ContentTypeKey, stored.Title, stored.DeletedBy, stored.Culture),
                Is.EqualTo((page, (Guid?)Site, "pages", "About", (Guid?)_user, (string?)null)));
            Assert.That(stored.DeletedUtc, Is.EqualTo(DateTime.UtcNow).Within(TimeSpan.FromMinutes(1)));
            Assert.That(stored.Members.OrderBy(m => m.Depth).Select(m => (m.NodeId, m.Depth)),
                Is.EqualTo(new[] { (page, 0), (zone, 1) }), "a member already in the bin keeps its own entry");
            Assert.That(await check.Set<ContentNode>().Where(n => n.IsDeleted).Select(n => n.Id).ToListAsync(),
                Is.EquivalentTo(new[] { page, zone, earlier }));
            Assert.That(await check.Set<ContentNode>().AnyAsync(n => n.Id == other && !n.IsDeleted), Is.True);
            await _routes.Received(1).DeleteByNodesAsync(
                Arg.Is<IReadOnlyCollection<Guid>>(ids => ids.Count == 2 && ids.Contains(page) && ids.Contains(zone)), Arg.Any<CancellationToken>());
            await _recorder.Received(1).RecordAsync(Arg.Is<ContentChange>(c => c.NodeId == page && c.Kind == ContentChangeKind.Deleted), Arg.Any<CancellationToken>());
            await _recorder.Received(1).RecordAsync(Arg.Is<ContentChange>(c => c.NodeId == zone && c.ContentTypeKey == "contentzones"), Arg.Any<CancellationToken>());
            _scope.Received(1).Begin(ChangeSetKind.Delete, page, null);
        });
    }

    [Test]
    public async Task MoveAsync_NoItem_OrItAlreadyDeleted_OrGone_ReturnsNull()
    {
        var deleted = await NodeAsync("pages", deleted: true);
        await using var ctx = TestContexts.Cms(_db);

        Assert.Multiple(async () =>
        {
            Assert.That(await Store(ctx).MoveAsync([new(Guid.NewGuid(), 1)]), Is.Null);
            Assert.That(await Store(ctx).MoveAsync([new(deleted, 0)]), Is.Null);
            Assert.That(await Store(ctx).MoveAsync([new(Guid.NewGuid(), 0)]), Is.Null);
            Assert.That(await ctx.Set<RecycleBinEntryDTO>().AnyAsync(), Is.False);
        });
    }

    [Test]
    public async Task MoveAsync_TitleFallsBackToTheNewestVersion_ThenEmpty_AndIsCut()
    {
        var older = new ContentVersion { Title = "Old", CreatedUtc = DateTime.UtcNow.AddDays(-1) };
        var newer = new ContentVersion { Title = "Newest fr", Culture = "fr", CreatedUtc = DateTime.UtcNow };
        var noDraft = await NodeAsync("articles", false, older, newer);
        var noVersion = await NodeAsync("articles");
        var longTitle = await NodeAsync("articles", false, Draft(new string('x', 600)));
        _scope.Current.Returns(Guid.NewGuid());

        await using var ctx = TestContexts.Cms(_db);
        var store = Store(ctx);
        var titles = new[]
        {
            (await store.MoveAsync([new(noDraft, 0)]))!.Title,
            (await store.MoveAsync([new(noVersion, 0)]))!.Title,
            (await store.MoveAsync([new(longTitle, 0)]))!.Title,
        };

        Assert.Multiple(() =>
        {
            Assert.That(titles[0], Is.EqualTo("Newest fr"));
            Assert.That(titles[1], Is.Empty);
            Assert.That(titles[2], Has.Length.EqualTo(RecycleBinStore.TitleMaxLength));
            _scope.DidNotReceive().Begin(Arg.Any<ChangeSetKind>(), Arg.Any<Guid?>(), Arg.Any<string?>());
        });
    }
}
