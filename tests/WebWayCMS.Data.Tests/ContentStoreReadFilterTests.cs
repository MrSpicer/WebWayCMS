using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.Permissions;

namespace WebWayCMS.Data.Tests;

/// <summary>The store's lists, pages and counts narrowed by the read filter; reads by id never are.</summary>
[TestFixture]
public class ContentStoreReadFilterTests
{
    private string _db = null!;
    private IContentPermissionFilters _filters = null!;

    [SetUp]
    public void SetUp()
    {
        _db = TestContexts.NewDb();
        _filters = Substitute.For<IContentPermissionFilters>();
        _filters.ForReadsAsync("contentblocks", Arg.Any<CancellationToken>()).Returns(ContentPermissionFilter.All);
    }

    private ContentStore<ContentBlockDTO> Store(CmsDbContext? context = null)
        => TestStore.Create<ContentBlockDTO>(context ?? TestContexts.Cms(_db), "contentblocks", ContentReadMode.Draft, readFilters: _filters);

    private async Task<Guid> DraftAsync(string title)
    {
        var dto = new ContentBlockDTO { Content = "c", Version = new ContentVersion { Title = title, Node = new ContentNode() } };
        await Store().SaveDraftAsync(dto, null);
        return dto.Version.Node.Id;
    }

    [Test]
    public async Task Reads_WithAFilter_ShowOnlyWhatItAllows()
    {
        var a = await DraftAsync("a");
        var b = await DraftAsync("b");
        var c = await DraftAsync("c");
        // Drafts are allowed by state; c is decided by an item rule that denies it.
        _filters.ForReadsAsync("contentblocks", Arg.Any<CancellationToken>()).Returns(new ContentPermissionFilter(false,
            [new ContentPermissionGrant(ContentVersionState.Draft, null)], null, [], [c]));
        var store = Store();

        var page = await store.GetCurrentDraftsPageAsync(0, 10);
        var all = await store.GetAllCurrentDraftsAsync();
        var found = await store.FindCurrentDraftsAsync(d => d.Content == "c");
        var counts = await store.CountCurrentDraftsByAsync(d => d.Content);

        Assert.Multiple(async () =>
        {
            Assert.That(page.Total, Is.EqualTo(2));
            Assert.That(page.Items.Select(i => i.Version.NodeId), Is.EquivalentTo(new[] { a, b }));
            Assert.That(all.Select(i => i.Version.NodeId), Is.EquivalentTo(new[] { a, b }));
            Assert.That(found.Select(i => i.Version.NodeId), Is.EquivalentTo(new[] { a, b }));
            Assert.That(counts["c"], Is.EqualTo(2));
            Assert.That(await store.GetCurrentDraftAsync(c), Is.Not.Null, "a read by id is not filtered");
        });
    }

    [Test]
    public async Task Reads_WithAFilterThatAllowsAll_OrNoFilters_ShowEverything()
    {
        await DraftAsync("a");
        await DraftAsync("b");

        var filtered = await Store().GetCurrentDraftsPageAsync(0, 10);
        var unfiltered = await TestStore.Create<ContentBlockDTO>(TestContexts.Cms(_db), "contentblocks", ContentReadMode.Draft)
            .GetCurrentDraftsPageAsync(0, 10);

        Assert.Multiple(() =>
        {
            Assert.That(filtered.Total, Is.EqualTo(2));
            Assert.That(unfiltered.Total, Is.EqualTo(2));
        });
    }
}
