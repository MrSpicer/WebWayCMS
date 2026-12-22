using NUnit.Framework;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.ContentTypes;
using WebWayCMS.Data.Services.Variants;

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

        Assert.Multiple(() =>
        {
            Assert.That(recent.Single().IsLive, Is.False, "the newest change is the never-published translation");
            Assert.That(recent.Select(r => (r.Culture, r.Segment)), Is.EqualTo(new[] { ("fr", "") }),
                "a row carries the variant its draft belongs to");
        });
    }

    [Test]
    public async Task GetVariantCountsByTypeAsync_DefaultVariant_IsThePlainCount()
    {
        var page = Node("pages");
        var translated = Node("pages");
        await SeedAsync(
            Version(page, 1, ContentVersionState.Published, true, T0),
            Version(translated, 1, ContentVersionState.Draft, true, T0),
            Version(translated, 0, ContentVersionState.Draft, true, T0, culture: "fr"));

        var counts = await new ContentOverviewService(NewContext())
            .GetVariantCountsByTypeAsync(new ContentVariant(string.Empty, string.Empty));

        Assert.That(counts["pages"], Is.EqualTo(new ContentTypeCounts(2, 1, 0)),
            "the default variant is the plain whole-item count, with no not-translated tag");
    }

    [Test]
    public async Task GetVariantCountsByTypeAsync_CountsTranslatedLivePendingAndNotTranslated()
    {
        var liveTranslated = Node("pages");
        var draftTranslated = Node("pages");
        var pendingTranslated = Node("pages");
        var untranslated = Node("pages");
        var frOnly = Node("pages");
        var deleted = Node("pages", isDeleted: true);
        await SeedAsync(
            // default-variant drafts: every item exists there (the deleted node does not count)
            Version(liveTranslated, 1, ContentVersionState.Published, true, T0),
            Version(draftTranslated, 1, ContentVersionState.Draft, true, T0),
            Version(pendingTranslated, 1, ContentVersionState.Published, true, T0),
            Version(untranslated, 1, ContentVersionState.Draft, true, T0),
            Version(frOnly, 1, ContentVersionState.Draft, true, T0),
            Version(deleted, 1, ContentVersionState.Draft, true, T0),
            // the fr variant's own state per item
            Version(liveTranslated, 0, ContentVersionState.Published, true, T0, culture: "fr"),
            Version(draftTranslated, 0, ContentVersionState.Draft, true, T0, culture: "fr"),
            Version(pendingTranslated, 0, ContentVersionState.Published, false, T0, culture: "fr"),
            Version(pendingTranslated, 1, ContentVersionState.Draft, true, T0, culture: "fr"),
            Version(frOnly, 0, ContentVersionState.Draft, true, T0, culture: "fr"));

        var counts = await new ContentOverviewService(NewContext())
            .GetVariantCountsByTypeAsync(new ContentVariant("fr", string.Empty));

        Assert.Multiple(() =>
        {
            Assert.That(counts["pages"].Total, Is.EqualTo(4), "the items with a fr draft (fr-only included)");
            Assert.That(counts["pages"].Live, Is.EqualTo(2));
            Assert.That(counts["pages"].Pending, Is.EqualTo(1));
            Assert.That(counts["pages"].NotTranslated, Is.EqualTo(1), "the default-only item");
        });
    }

    [Test]
    public async Task GetRecentlyChangedInVariantAsync_ListsTheVariantsOwnChanges()
    {
        var page = Node("pages");
        var article = Node("Articles");
        var otherCulture = Node("pages");
        await SeedAsync(
            Version(page, 1, ContentVersionState.Published, false, T0),
            Version(page, 2, ContentVersionState.Draft, true, T0.AddHours(1), culture: "fr"),
            Version(page, 3, ContentVersionState.Draft, true, T0.AddHours(2)),
            Version(article, 1, ContentVersionState.Draft, true, T0.AddHours(3), culture: "fr"),
            Version(otherCulture, 1, ContentVersionState.Draft, true, T0.AddHours(4), culture: "de"));
        var service = new ContentOverviewService(NewContext());
        var fr = new ContentVariant("fr", string.Empty);

        var recent = await service.GetRecentlyChangedInVariantAsync(fr, ["pages", "articles"], 10);
        var one = await service.GetRecentlyChangedInVariantAsync(fr, ["pages", "articles"], 1);

        Assert.Multiple(() =>
        {
            Assert.That(recent.Select(r => r.NodeId), Is.EqualTo(new[] { article.Id, page.Id }),
                "newest first, only the fr drafts, one per item");
            Assert.That(recent[0], Is.EqualTo(new RecentContentItem(
                article.Id, "Articles", "Articles 1", null, ContentVersionState.Draft, T0.AddHours(3), false, "fr")));
            Assert.That(one, Has.Count.EqualTo(1));
        });
    }

    [Test]
    public async Task GetRecentlyChangedInVariantAsync_ReportsLiveInTheVariant()
    {
        var page = Node("pages");
        await SeedAsync(
            Version(page, 0, ContentVersionState.Published, true, T0, culture: "fr"),
            Version(page, 1, ContentVersionState.Draft, true, T0.AddMinutes(1)));

        var recent = await new ContentOverviewService(NewContext())
            .GetRecentlyChangedInVariantAsync(new ContentVariant("fr", string.Empty), ["pages"], 10);

        Assert.That(recent.Single().IsLive, Is.True, "live is reported in the changed version's own variant");
    }

    [Test]
    public async Task GetRecentlyChangedInVariantAsync_NoKeysNothingToTakeOrNullKeys()
    {
        var service = new ContentOverviewService(NewContext());
        var variant = new ContentVariant("fr", string.Empty);

        Assert.Multiple(async () =>
        {
            Assert.That(await service.GetRecentlyChangedInVariantAsync(variant, [], 10), Is.Empty);
            Assert.That(await service.GetRecentlyChangedInVariantAsync(variant, ["pages"], 0), Is.Empty);
            Assert.That(() => service.GetRecentlyChangedInVariantAsync(variant, null!, 1), Throws.ArgumentNullException);
        });
    }

    [Test]
    public async Task GetInReviewAsync_ListsTheVariantsDraftsInReview_LongestWaitingFirst()
    {
        var older = Node("pages");
        var newer = Node("Articles");
        var approved = Node("pages");
        var french = Node("pages");
        var deleted = Node("pages", isDeleted: true);
        await SeedAsync(
            Version(older, 1, ContentVersionState.Published, false, T0),
            Version(older, 2, ContentVersionState.InReview, true, T0.AddHours(1), note: "Fixed"),
            Version(newer, 1, ContentVersionState.InReview, true, T0.AddHours(2)),
            Version(approved, 1, ContentVersionState.Approved, true, T0.AddHours(3)),
            Version(french, 1, ContentVersionState.InReview, true, T0, culture: "fr"),
            Version(deleted, 1, ContentVersionState.InReview, true, T0));
        var service = new ContentOverviewService(NewContext());

        var waiting = await service.GetInReviewAsync(ContentVariant.Default, ["pages", "articles"], 10);
        var one = await service.GetInReviewAsync(ContentVariant.Default, ["pages", "articles"], 1);

        Assert.Multiple(() =>
        {
            Assert.That(waiting.Select(r => r.NodeId), Is.EqualTo(new[] { older.Id, newer.Id }));
            Assert.That(waiting[0], Is.EqualTo(new RecentContentItem(
                older.Id, "pages", "pages 2", "Fixed", ContentVersionState.InReview, T0.AddHours(1), true)));
            Assert.That(one.Select(r => r.NodeId), Is.EqualTo(new[] { older.Id }));
        });
    }

    [Test]
    public async Task GetInReviewAsync_NoKeysOrNothingToTake_IsEmpty()
    {
        var service = new ContentOverviewService(NewContext());

        Assert.Multiple(async () =>
        {
            Assert.That(await service.GetInReviewAsync(ContentVariant.Default, [], 10), Is.Empty);
            Assert.That(await service.GetInReviewAsync(ContentVariant.Default, ["pages"], 0), Is.Empty);
        });
    }
}
