using NUnit.Framework;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.ContentTypes;

namespace WebWayCMS.Data.Tests;

[TestFixture]
public class ContentOverviewServiceTests
{
    private string _db = null!;
    private static readonly DateTime T0 = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    [SetUp]
    public void SetUp() => _db = TestContexts.NewDb();

    private CmsDbContext NewContext() => TestContexts.Cms(_db);

    private static ContentVersion Version(
        ContentNode node, int number, ContentVersionState state, bool isCurrentDraft, DateTime created,
        string culture = "", string? note = null)
        => new()
        {
            Id = Guid.NewGuid(),
            NodeId = node.Id,
            Node = node,
            VersionNumber = number,
            Culture = culture,
            State = state,
            IsCurrentDraft = isCurrentDraft,
            Title = node.ContentTypeKey + " " + number,
            ChangeNote = note,
            CreatedUtc = created,
        };

    private static ContentNode Node(string key, bool isDeleted = false)
        => new() { Id = Guid.NewGuid(), ContentTypeKey = key, IsDeleted = isDeleted, CreatedUtc = T0 };

    private async Task SeedAsync(params ContentVersion[] versions)
    {
        await using var ctx = NewContext();
        foreach (var node in versions.Select(v => v.Node).Distinct())
            ctx.Set<ContentNode>().Add(node);
        foreach (var version in versions)
            ctx.Set<ContentVersion>().Add(version);
        await ctx.SaveChangesAsync();
    }

    [Test]
    public void Constructor_NullContext_Throws() =>
        Assert.That(() => new ContentOverviewService(null!), Throws.ArgumentNullException);

    [Test]
    public async Task GetCountsByTypeAsync_CountsLiveDraftOnlyAndPendingPerType()
    {
        var livePage = Node("pages");
        var pendingPage = Node("pages");
        var draftPage = Node("pages");
        var deletedPage = Node("pages", isDeleted: true);
        var twoVariantArticle = Node("articles");
        var mixedCaseArticle = Node("Articles");
        await SeedAsync(
            Version(livePage, 1, ContentVersionState.Published, true, T0),
            Version(pendingPage, 1, ContentVersionState.Published, false, T0),
            Version(pendingPage, 2, ContentVersionState.Draft, true, T0),
            Version(draftPage, 1, ContentVersionState.Draft, true, T0),
            Version(deletedPage, 1, ContentVersionState.Published, true, T0),
            Version(twoVariantArticle, 1, ContentVersionState.Draft, true, T0),
            Version(twoVariantArticle, 2, ContentVersionState.Draft, true, T0, culture: "fr"),
            Version(mixedCaseArticle, 1, ContentVersionState.Published, true, T0));

        var counts = await new ContentOverviewService(NewContext()).GetCountsByTypeAsync();

        Assert.Multiple(() =>
        {
            Assert.That(counts["pages"], Is.EqualTo(new ContentTypeCounts(3, 2, 1)));
            Assert.That(counts["pages"].DraftOnly, Is.EqualTo(1));
            Assert.That(counts["ARTICLES"], Is.EqualTo(new ContentTypeCounts(2, 1, 0)));
            Assert.That(counts.ContainsKey("images"), Is.False);
            Assert.That(ContentTypeCounts.Empty.DraftOnly, Is.Zero);
        });
    }

    [Test]
    public async Task GetRecentlyChangedAsync_NewestFirstOnePerItemFilteredByKey()
    {
        var page = Node("pages");
        var article = Node("Articles");
        var widget = Node("widgets");
        var deleted = Node("pages", isDeleted: true);
        await SeedAsync(
            Version(page, 1, ContentVersionState.Published, false, T0),
            Version(page, 2, ContentVersionState.Draft, true, T0.AddHours(3), note: "Edited"),
            Version(page, 3, ContentVersionState.Draft, true, T0.AddHours(2), culture: "fr"),
            Version(article, 1, ContentVersionState.Draft, true, T0.AddHours(1), note: "Created"),
            Version(widget, 1, ContentVersionState.Published, true, T0.AddHours(5)),
            Version(deleted, 1, ContentVersionState.Draft, true, T0.AddHours(6)));
        var service = new ContentOverviewService(NewContext());

        var recent = await service.GetRecentlyChangedAsync(["pages", "articles"], 10);
        var one = await service.GetRecentlyChangedAsync(["pages", "articles"], 1);

        Assert.Multiple(() =>
        {
            Assert.That(recent.Select(r => r.NodeId), Is.EqualTo(new[] { page.Id, article.Id }));
            Assert.That(recent[0], Is.EqualTo(new RecentContentItem(
                page.Id, "pages", "pages 2", "Edited", ContentVersionState.Draft, T0.AddHours(3), true)));
            Assert.That(recent[1].IsLive, Is.False);
            Assert.That(one, Has.Count.EqualTo(1));
        });
    }

    [Test]
    public async Task GetRecentlyChangedAsync_NoKeysOrNothingToTake_IsEmpty()
    {
        var service = new ContentOverviewService(NewContext());

        Assert.Multiple(async () =>
        {
            Assert.That(await service.GetRecentlyChangedAsync([], 10), Is.Empty);
            Assert.That(await service.GetRecentlyChangedAsync(["pages"], 0), Is.Empty);
            Assert.That(() => service.GetRecentlyChangedAsync(null!, 1), Throws.ArgumentNullException);
        });
    }

    [Test]
    public async Task GetCountsByTypeAsync_CountsTheDefaultVariantOnly()
    {
        var page = Node("pages");
        var frenchOnlyLive = Node("pages");
        await SeedAsync(
            Version(page, 1, ContentVersionState.Published, true, T0),
            Version(page, 0, ContentVersionState.Draft, true, T0, culture: "fr"),
            Version(frenchOnlyLive, 0, ContentVersionState.Published, true, T0, culture: "fr"));

        var counts = await new ContentOverviewService(NewContext()).GetCountsByTypeAsync();

        Assert.That(counts["pages"], Is.EqualTo(new ContentTypeCounts(1, 1, 0)),
            "a translation's draft does not make the item pending, and is not another item");
    }

    [Test]
    public async Task GetRecentlyChangedAsync_ReportsLiveInTheChangedVersionsVariant()
    {
        var page = Node("pages");
        await SeedAsync(
            Version(page, 1, ContentVersionState.Published, true, T0),
            Version(page, 0, ContentVersionState.Draft, true, T0.AddMinutes(1), culture: "fr"));

        var recent = await new ContentOverviewService(NewContext()).GetRecentlyChangedAsync(["pages"], 5);

        Assert.That(recent.Single().IsLive, Is.False, "the newest change is the never-published translation");
    }
}
