using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Review;
using WebWayCMS.Data.Services.Variants;

namespace WebWayCMS.Data.Tests.Review;

[TestFixture]
public class ContentReviewLookupTests
{
    private string _db = null!;

    [SetUp]
    public void SetUp() => _db = TestContexts.NewDb();

    private Guid Node(ContentVersionState state, bool isCurrentDraft = true, string culture = "", bool deleted = false)
    {
        var nodeId = Guid.NewGuid();
        using var db = TestContexts.Cms(_db);
        db.Add(new ContentNode { Id = nodeId, ContentTypeKey = "pages", IsDeleted = deleted });
        db.Add(new ContentVersion { Id = Guid.NewGuid(), NodeId = nodeId, State = state, IsCurrentDraft = isCurrentDraft, Culture = culture });
        db.SaveChanges();
        return nodeId;
    }

    [Test]
    public async Task GetAsync_ReportsOnlyCurrentDraftsInReviewOrApproved()
    {
        var inReview = Node(ContentVersionState.InReview);
        var approved = Node(ContentVersionState.Approved);
        var draft = Node(ContentVersionState.Draft);
        var old = Node(ContentVersionState.InReview, isCurrentDraft: false);
        var deleted = Node(ContentVersionState.InReview, deleted: true);
        var lookup = new ContentReviewLookup(TestContexts.Cms(_db));

        Assert.Multiple(async () =>
        {
            Assert.That(await lookup.GetAsync(inReview), Is.EqualTo(ContentVersionState.InReview));
            Assert.That(await lookup.GetAsync(approved), Is.EqualTo(ContentVersionState.Approved));
            Assert.That(await lookup.GetAsync(draft), Is.Null);
            Assert.That(await lookup.GetAsync(old), Is.Null);
            Assert.That(await lookup.GetAsync(deleted), Is.Null);
        });
    }

    [Test]
    public async Task GetAsync_ReadsTheAmbientVariant_OncePerLookup()
    {
        var french = Node(ContentVersionState.InReview, culture: "fr");
        var scope = Substitute.For<IContentVariantScope>();
        scope.Current.Returns(new ContentVariant("fr", string.Empty));
        var lookup = new ContentReviewLookup(TestContexts.Cms(_db), scope);

        var first = await lookup.GetAsync(french);
        var added = Node(ContentVersionState.InReview, culture: "fr");

        Assert.Multiple(async () =>
        {
            Assert.That(first, Is.EqualTo(ContentVersionState.InReview));
            Assert.That(await lookup.GetAsync(added), Is.Null, "read once, at the first call");
            Assert.That(await new ContentReviewLookup(TestContexts.Cms(_db)).GetAsync(french), Is.Null, "the default variant");
        });
    }

    [Test]
    public void Constructor_NullContext_Throws()
        => Assert.That(() => new ContentReviewLookup(null!), Throws.ArgumentNullException);
}
