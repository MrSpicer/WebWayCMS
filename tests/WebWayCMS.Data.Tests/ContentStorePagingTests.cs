using NUnit.Framework;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;

namespace WebWayCMS.Data.Tests;

[TestFixture]
public class ContentStorePagingTests
{
    private const string ListRelation = "ArticleListId";
    private string _db = null!;

    [SetUp]
    public void SetUp() => _db = TestContexts.NewDb();

    private CmsDbContext NewContext() => TestContexts.Cms(_db);

    private ContentStore<ArticleDTO> Articles() => TestStore.Create<ArticleDTO>(NewContext(), "articles", ContentReadMode.Draft);

    private async Task<Guid> ArticleAsync(string title, Guid? list = null)
    {
        var article = new ArticleDTO { Body = "b", Version = new ContentVersion { Title = title, Node = new ContentNode() } };
        if (list.HasValue)
            article.Version.SetRelation(ListRelation, list, RelationKind.Containment);
        await Articles().SaveDraftAsync(article, null);
        return article.Version.Node.Id;
    }

    private static void AssertNewestFirst(IReadOnlyList<ArticleDTO> items)
        => Assert.That(items.Select(i => i.Version.CreatedUtc), Is.Ordered.Descending);

    [Test]
    public async Task GetCurrentDraftsPageAsync_PagesNewestFirst_WithTheTotal()
    {
        var ids = new List<Guid>();
        for (var i = 0; i < 5; i++)
            ids.Add(await ArticleAsync($"A{i}"));

        var first = await Articles().GetCurrentDraftsPageAsync(0, 2);
        var second = await Articles().GetCurrentDraftsPageAsync(2, 2);
        var last = await Articles().GetCurrentDraftsPageAsync(4, 2);

        Assert.Multiple(() =>
        {
            Assert.That((first.Total, first.Skip, first.Take, first.Items.Count), Is.EqualTo((5, 0, 2, 2)));
            Assert.That(second.Items, Has.Count.EqualTo(2));
            Assert.That(last.Items, Has.Count.EqualTo(1));
            Assert.That(first.Items.Concat(second.Items).Concat(last.Items).Select(a => a.Version.Node.Id), Is.EquivalentTo(ids));
            AssertNewestFirst(first.Items.Concat(second.Items).Concat(last.Items).ToList());
        });
    }

    [Test]
    public async Task GetCurrentDraftsPageAsync_SkipPastTheEnd_IsEmptyWithTheTotal()
    {
        await ArticleAsync("A");

        var page = await Articles().GetCurrentDraftsPageAsync(10, 5);

        Assert.That((page.Items.Count, page.Total, page.Skip), Is.EqualTo((0, 1, 10)));
    }

    [Test]
    public async Task GetCurrentDraftsPageAsync_NormalizesSkipAndTake()
    {
        await ArticleAsync("A");

        var page = await Articles().GetCurrentDraftsPageAsync(-3, 0);

        Assert.That((page.Skip, page.Take, page.Items.Count), Is.EqualTo((0, ContentPaging.DefaultTake, 1)));
    }

    [Test]
    public async Task FindCurrentDraftsRelatedPageAsync_PagesOneTargetsItems()
    {
        var list = Guid.NewGuid();
        var a = await ArticleAsync("A", list);
        var b = await ArticleAsync("B", list);
        await ArticleAsync("Other", Guid.NewGuid());

        var page = await Articles().FindCurrentDraftsRelatedPageAsync(ListRelation, list, 0, 1);
        var rest = await Articles().FindCurrentDraftsRelatedPageAsync(ListRelation, list, 1, 1);

        Assert.Multiple(() =>
        {
            Assert.That(page.Total, Is.EqualTo(2));
            Assert.That(page.Items.Concat(rest.Items).Select(i => i.Version.Node.Id), Is.EquivalentTo(new[] { a, b }));
        });
    }

    [Test]
    public async Task FindCurrentDraftsWithoutRelationPageAsync_PagesTheItemsLackingTheRelation()
    {
        var root = await ArticleAsync("Root");
        await ArticleAsync("Child", root);

        var page = await Articles().FindCurrentDraftsWithoutRelationPageAsync(ListRelation, 0, 10);

        Assert.Multiple(() =>
        {
            Assert.That(page.Total, Is.EqualTo(1));
            Assert.That(page.Items.Single().Version.Node.Id, Is.EqualTo(root));
        });
    }

    [Test]
    public async Task FindCurrentDraftsRelatedToAnyAsync_ReturnsTheItemsOfEveryTarget()
    {
        var listA = Guid.NewGuid();
        var listB = Guid.NewGuid();
        var a = await ArticleAsync("A", listA);
        var b = await ArticleAsync("B", listB);
        await ArticleAsync("C", Guid.NewGuid());

        var found = await Articles().FindCurrentDraftsRelatedToAnyAsync(ListRelation, [listA, listB]);

        Assert.Multiple(() =>
        {
            Assert.That(found.Select(i => i.Version.Node.Id), Is.EquivalentTo(new[] { a, b }));
            AssertNewestFirst(found);
        });
    }

    [Test]
    public async Task FindCurrentDraftsRelatedToAnyAsync_NoTargets_IsEmpty()
    {
        await ArticleAsync("A", Guid.NewGuid());

        Assert.That(await Articles().FindCurrentDraftsRelatedToAnyAsync(ListRelation, []), Is.Empty);
    }
}
