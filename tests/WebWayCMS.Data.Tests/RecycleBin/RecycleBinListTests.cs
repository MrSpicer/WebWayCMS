using Microsoft.EntityFrameworkCore;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.ContentTypes;
using WebWayCMS.Data.Services.Lifecycle;
using WebWayCMS.Data.Services.RecycleBin;
using WebWayCMS.Data.Services.Variants;

namespace WebWayCMS.Data.Tests.RecycleBin;

/// <summary>The bin store's reads (lists, types, nodes) and the purge's record.</summary>
[TestFixture]
public class RecycleBinListTests
{
    private string _db = null!;
    private Guid _owner;

    [SetUp]
    public void SetUp()
    {
        _db = TestContexts.NewDb();
        _owner = Guid.NewGuid();
    }

    private CmsDbContext NewContext() => TestContexts.Cms(_db);

    private static RecycleBinStore Store(CmsDbContext ctx, IContentChangeRecorder? recorder = null)
        => new(ctx, Substitute.For<ICMSRouteService>(), Substitute.For<IChangeSetScope>(), Substitute.For<IContentTypeRegistry>(),
            Substitute.For<IServiceProvider>(), recorder);

    /// <summary>A binned item of <paramref name="type"/> with a default current draft in <paramref name="state"/>.</summary>
    private async Task<RecycleBinEntryDTO> BinnedAsync(string type, DateTime deleted, ContentVersionState state = ContentVersionState.Draft, Guid? createdBy = null)
    {
        await using var ctx = NewContext();
        var node = new ContentNode { Id = Guid.NewGuid(), ContentTypeKey = type, IsDeleted = true, CreatedBy = createdBy };
        ctx.Set<ContentNode>().Add(node);
        ctx.Set<ContentVersion>().Add(new ContentVersion { Id = Guid.NewGuid(), NodeId = node.Id, Title = type, IsCurrentDraft = true, State = state });
        var entry = new RecycleBinEntryDTO { Id = Guid.NewGuid(), NodeId = node.Id, ContentTypeKey = type, Title = type, DeletedUtc = deleted };
        entry.Members.Add(new RecycleBinEntryNodeDTO { EntryId = entry.Id, NodeId = node.Id });
        ctx.Set<RecycleBinEntryDTO>().Add(entry);
        await ctx.SaveChangesAsync();
        return entry;
    }

    [Test]
    public async Task ListAsync_NewestFirst_ByType_Paged()
    {
        var old = await BinnedAsync("pages", new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        var mid = await BinnedAsync("articles", new DateTime(2026, 2, 1, 0, 0, 0, DateTimeKind.Utc));
        var recent = await BinnedAsync("pages", new DateTime(2026, 3, 1, 0, 0, 0, DateTimeKind.Utc));

        await using var ctx = NewContext();
        var store = Store(ctx);
        var all = await store.ListAsync(new RecycleBinListQuery());
        var pages = await store.ListAsync(new RecycleBinListQuery("pages", Skip: 1, Take: 1));
        var clamped = await store.ListAsync(new RecycleBinListQuery(Skip: -3, Take: 0));

        Assert.Multiple(async () =>
        {
            Assert.That(all.Entries.Select(e => e.Id), Is.EqualTo(new[] { recent.Id, mid.Id, old.Id }));
            Assert.That(all.Total, Is.EqualTo(3));
            Assert.That(all.Entries[0].Members, Has.Count.EqualTo(1));
            Assert.That(pages.Entries.Select(e => e.Id), Is.EqualTo(new[] { old.Id }));
            Assert.That(pages.Total, Is.EqualTo(2));
            Assert.That(clamped.Entries.Select(e => e.Id), Is.EqualTo(new[] { recent.Id }));
            Assert.That(await store.ListContentTypesAsync(), Is.EqualTo(new[] { "articles", "pages" }));
            Assert.That(await store.ListIdsAsync(), Is.EqualTo(new[] { old.Id, mid.Id, recent.Id }));
            Assert.That(await store.ListIdsAsync(new DateTime(2026, 2, 15, 0, 0, 0, DateTimeKind.Utc)), Is.EqualTo(new[] { old.Id, mid.Id }));
            Assert.That(() => store.ListAsync(null!), Throws.ArgumentNullException);
        });
    }

    [Test]
    public async Task ListAsync_Visible_ListsMatchingItems_AndTheUsersOwn()
    {
        var day = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var published = await BinnedAsync("pages", day, ContentVersionState.Published);
        var own = await BinnedAsync("pages", day.AddDays(1), createdBy: _owner);
        await BinnedAsync("pages", day.AddDays(2));

        await using var ctx = NewContext();
        var visible = await Store(ctx).ListAsync(new RecycleBinListQuery
        {
            Visible = v => v.State == ContentVersionState.Published,
            CreatedBy = _owner,
        });
        var anonymous = await Store(ctx).ListAsync(new RecycleBinListQuery { Visible = v => v.State == ContentVersionState.Published });

        Assert.Multiple(() =>
        {
            Assert.That(visible.Entries.Select(e => e.Id), Is.EqualTo(new[] { own.Id, published.Id }));
            Assert.That(anonymous.Entries.Select(e => e.Id), Is.EqualTo(new[] { published.Id }));
        });
    }

    [Test]
    public async Task ListParentOptionsAsync_ListsLiveItemsOfTheTypes_ByTitle()
    {
        await using (var seed = NewContext())
        {
            foreach (var (type, title, deleted) in new[] { ("faqtopics", "Zeta", false), ("faqtopics", "Alpha", false), ("faqtopics", "Gone", true), ("pages", "Page", false) })
            {
                var node = new ContentNode { Id = Guid.NewGuid(), ContentTypeKey = type, IsDeleted = deleted };
                seed.Set<ContentNode>().Add(node);
                seed.Set<ContentVersion>().Add(new ContentVersion { Id = Guid.NewGuid(), NodeId = node.Id, Title = title, IsCurrentDraft = true });
                seed.Set<ContentVersion>().Add(new ContentVersion { Id = Guid.NewGuid(), NodeId = node.Id, Title = title + " (fr)", Culture = "fr", IsCurrentDraft = true });
            }
            await seed.SaveChangesAsync();
        }

        await using var ctx = NewContext();
        var all = await Store(ctx).ListParentOptionsAsync(["faqtopics"], 10);
        var one = await Store(ctx).ListParentOptionsAsync(["faqtopics", "pages"], 0);

        Assert.Multiple(() =>
        {
            Assert.That(all.Select(o => (o.Title, o.ContentTypeKey)), Is.EqualTo(new[] { ("Alpha", "faqtopics"), ("Zeta", "faqtopics") }));
            Assert.That(one.Select(o => o.Title), Is.EqualTo(new[] { "Alpha" }));
            Assert.That(() => Store(ctx).ListParentOptionsAsync(null!, 1), Throws.ArgumentNullException);
        });
    }

    [Test]
    public async Task GetNodeAsync_FindsDeletedItems_AndNothingElse()
    {
        var entry = await BinnedAsync("pages", DateTime.UtcNow);

        await using var ctx = NewContext();
        Assert.Multiple(async () =>
        {
            Assert.That((await Store(ctx).GetNodeAsync(entry.NodeId))!.IsDeleted, Is.True);
            Assert.That(await Store(ctx).GetNodeAsync(Guid.NewGuid()), Is.Null);
        });
    }

    [Test]
    public async Task RemoveAsync_RecordsTheItemPurged_InItsVariant()
    {
        var entry = await BinnedAsync("pages", DateTime.UtcNow);
        entry.Culture = "fr";
        entry.Segment = null;
        var recorder = Substitute.For<IContentChangeRecorder>();

        await using var ctx = NewContext();
        await Store(ctx, recorder).RemoveAsync(entry);
        entry.Culture = null;
        await Store(ctx, recorder).RemoveAsync(entry);

        await recorder.Received(1).RecordAsync(
            Arg.Is<ContentChange>(c => c.NodeId == entry.NodeId && c.Kind == ContentChangeKind.Purged && c.Variant == new ContentVariant("fr", string.Empty)),
            Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task ListAsync_OwnEntries_AreThoseWhoseEveryContentItemTheUserCreated()
    {
        var day = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var withOthersPage = await BinnedAsync("pages", day, createdBy: _owner);
        await AddMemberAsync(withOthersPage, "pages", Guid.NewGuid());
        var withSystemsPage = await BinnedAsync("pages", day.AddDays(1), createdBy: _owner);
        await AddMemberAsync(withSystemsPage, "pages", null);
        var withOthersWidget = await BinnedAsync("pages", day.AddDays(2), createdBy: _owner);
        await AddMemberAsync(withOthersWidget, "contentzones", null);
        await AddMemberAsync(withOthersWidget, "contentzoneitems", Guid.NewGuid());
        await AddMemberAsync(withOthersWidget, "pages", _owner);
        var translation = await BinnedAsync("pages", day.AddDays(3), createdBy: _owner);
        await MakeTranslationAsync(translation);
        var othersTranslation = await BinnedAsync("pages", day.AddDays(4), createdBy: Guid.NewGuid());
        await MakeTranslationAsync(othersTranslation);

        await using var ctx = NewContext();
        var own = await Store(ctx).ListAsync(new RecycleBinListQuery { Visible = _ => false, CreatedBy = _owner });

        Assert.That(own.Entries.Select(e => e.Id), Is.EqualTo(new[] { translation.Id, withOthersWidget.Id }));
    }

    private async Task AddMemberAsync(RecycleBinEntryDTO entry, string type, Guid? createdBy)
    {
        await using var ctx = NewContext();
        var node = new ContentNode { Id = Guid.NewGuid(), ContentTypeKey = type, IsDeleted = true, CreatedBy = createdBy };
        ctx.Set<ContentNode>().Add(node);
        ctx.Set<RecycleBinEntryNodeDTO>().Add(new RecycleBinEntryNodeDTO { EntryId = entry.Id, NodeId = node.Id, Depth = 1 });
        await ctx.SaveChangesAsync();
    }

    /// <summary>Turns the entry into one of a translation, which names no members.</summary>
    private async Task MakeTranslationAsync(RecycleBinEntryDTO entry)
    {
        await using var ctx = NewContext();
        var row = await ctx.Set<RecycleBinEntryDTO>().Include(e => e.Members).SingleAsync(e => e.Id == entry.Id);
        (row.Culture, row.Segment) = ("fr", string.Empty);
        row.Members.Clear();
        await ctx.SaveChangesAsync();
    }
}
