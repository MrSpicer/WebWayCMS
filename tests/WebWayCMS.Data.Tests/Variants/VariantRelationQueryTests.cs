using NUnit.Framework;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.Variants;

namespace WebWayCMS.Data.Tests.Variants;

/// <summary>
/// Relation queries and containment visibility in a translation: rows the default variant owns are read from the
/// default version, a variant-only node keeps its own, and the varying (reference) rows stay the translation's.
/// </summary>
[TestFixture]
public class VariantRelationQueryTests
{
    private const string ListRelation = "ArticleListId";
    private const string TagRelation = "Tag";
    private static readonly ContentVariant Fr = new("fr", string.Empty);

    private string _db = null!;
    private ContentVariantScope _scope = null!;

    [SetUp]
    public void SetUp()
    {
        _db = TestContexts.NewDb();
        _scope = new ContentVariantScope();
    }

    private CmsDbContext NewContext() => TestContexts.Cms(_db);

    private ContentStore<ArticleDTO> Articles(CmsDbContext ctx, IContentReadContext? readContext = null)
        => TestStore.Create<ArticleDTO>(ctx, "articles", variantScope: _scope,
            readContext: readContext ?? new VariantReadContext(ContentReadMode.Published));

    private ContentStore<ArticleListDTO> Lists(CmsDbContext ctx, IContentReadContext? readContext = null)
        => TestStore.Create<ArticleListDTO>(ctx, "articlelists", variantScope: _scope,
            readContext: readContext ?? new VariantReadContext(ContentReadMode.Published));

    /// <summary>A list in the current write scope, published unless <paramref name="publish"/> is false.</summary>
    private async Task<Guid> ListAsync(string title, bool publish = true)
    {
        await using var ctx = NewContext();
        var store = Lists(ctx);
        var list = new ArticleListDTO { Version = new ContentVersion { Title = title, Node = new ContentNode() } };
        await store.SaveDraftAsync(list, null);
        if (publish)
            await store.PublishAsync(list.Version.Node.Id);
        return list.Version.Node.Id;
    }

    /// <summary>An article in the current write scope, in <paramref name="list"/> at <paramref name="ordinal"/>.</summary>
    private async Task<Guid> ArticleAsync(string title, Guid list, int ordinal = 0, Guid? tag = null, bool publish = true)
    {
        await using var ctx = NewContext();
        var store = Articles(ctx);
        var article = new ArticleDTO { Body = "b", Version = new ContentVersion { Title = title, Node = new ContentNode() } };
        article.Version.SetRelation(ListRelation, list, RelationKind.Containment, string.Empty, ordinal);
        if (tag is { } t)
            article.Version.SetRelation(TagRelation, t, RelationKind.Reference);
        await store.SaveDraftAsync(article, null);
        if (publish)
            await store.PublishAsync(article.Version.Node.Id);
        return article.Version.Node.Id;
    }

    /// <summary>Creates the fr variant of <paramref name="nodeId"/>, applies <paramref name="edit"/> and saves it.</summary>
    private async Task TranslateAsync(Guid nodeId, Action<ArticleDTO>? edit = null, bool publish = false)
    {
        await using var ctx = NewContext();
        var store = Articles(ctx);
        await store.CreateVariantAsync(nodeId, Fr);
        using (_scope.Use(Fr))
        {
            var draft = (await store.GetCurrentDraftAsync(nodeId))!;
            draft.Version.Title += " (fr)";
            edit?.Invoke(draft);
            await store.SaveDraftAsync(draft, null);
            if (publish)
                await store.PublishAsync(nodeId);
        }
    }

    /// <summary>Moves the default variant's draft of <paramref name="nodeId"/> to <paramref name="list"/>.</summary>
    private async Task MoveDefaultAsync(Guid nodeId, Guid list, bool publish = false)
    {
        await using var ctx = NewContext();
        var store = Articles(ctx);
        var draft = (await store.GetCurrentDraftAsync(nodeId))!;
        draft.Version.SetRelation(ListRelation, list, RelationKind.Containment);
        await store.SaveDraftAsync(draft, null);
        if (publish)
            await store.PublishAsync(nodeId);
    }

    [Test]
    public async Task FindCurrentDraftsRelated_InATranslationScope_ReturnsTheScopeDrafts_ByTheDefaultContainment()
    {
        var listA = await ListAsync("A");
        var listB = await ListAsync("B");
        var moved = await ArticleAsync("moved", listA);
        await TranslateAsync(moved);
        await MoveDefaultAsync(moved, listB);
        Guid frOnly;
        using (_scope.Use(Fr))
            frOnly = await ArticleAsync("fr only", listB, ordinal: 0);

        await using var ctx = NewContext();
        List<ArticleDTO> inA;
        List<ArticleDTO> inB;
        using (_scope.Use(Fr))
        {
            inA = await Articles(ctx).FindCurrentDraftsRelatedAsync(ListRelation, listA);
            inB = await Articles(ctx).FindCurrentDraftsRelatedAsync(ListRelation, listB);
        }

        Assert.Multiple(() =>
        {
            Assert.That(inA, Is.Empty, "the translation's stale row is ignored: the default moved it");
            Assert.That(inB.Select(a => a.Version.Node.Id), Is.EquivalentTo(new[] { moved, frOnly }));
            Assert.That(inB.All(a => a.Version.Culture == "fr"), Is.True, "the scope's drafts are returned");
            Assert.That(inB.Single(a => a.Version.Node.Id == moved).Version.TargetOf(ListRelation), Is.EqualTo(listB),
                "the overlay puts the default's containment on the returned translation");
        });
    }

    [Test]
    public async Task FindCurrentDraftsRelated_InATranslationScope_OrdersByTheDefaultOrdinal()
    {
        var list = await ListAsync("A");
        var first = await ArticleAsync("first", list, ordinal: 0);
        var second = await ArticleAsync("second", list, ordinal: 1);
        // The translations swap their own (ignored) ordinals.
        await TranslateAsync(first, d => d.Version.SetRelation(ListRelation, list, RelationKind.Containment, string.Empty, 5));
        await TranslateAsync(second, d => d.Version.SetRelation(ListRelation, list, RelationKind.Containment, string.Empty, 0));

        await using var ctx = NewContext();
        List<ArticleDTO> drafts;
        ContentPage<ArticleDTO> page;
        using (_scope.Use(Fr))
        {
            drafts = await Articles(ctx).FindCurrentDraftsRelatedAsync(ListRelation, list);
            page = await Articles(ctx).FindCurrentDraftsRelatedPageAsync(ListRelation, list, 0, 10);
        }

        Assert.Multiple(() =>
        {
            Assert.That(drafts.Select(a => a.Version.Node.Id), Is.EqualTo(new[] { first, second }));
            Assert.That(page.Items.Select(a => a.Version.Node.Id), Is.EqualTo(new[] { first, second }));
            Assert.That(page.Total, Is.EqualTo(2));
        });
    }

    [Test]
    public async Task FindCurrentDraftsRelated_InATranslationScope_MatchesAReferenceOnTheTranslationsOwnRows()
    {
        var list = await ListAsync("A");
        var tagEn = Guid.NewGuid();
        var tagFr = Guid.NewGuid();
        var article = await ArticleAsync("tagged", list, tag: tagEn);
        await TranslateAsync(article, d => d.Version.SetRelation(TagRelation, tagFr, RelationKind.Reference));

        await using var ctx = NewContext();
        List<ArticleDTO> byFrTag;
        List<ArticleDTO> byEnTag;
        List<ArticleDTO> byAny;
        using (_scope.Use(Fr))
        {
            byFrTag = await Articles(ctx).FindCurrentDraftsRelatedAsync(TagRelation, tagFr);
            byEnTag = await Articles(ctx).FindCurrentDraftsRelatedAsync(TagRelation, tagEn);
            byAny = await Articles(ctx).FindCurrentDraftsRelatedToAnyAsync(TagRelation, [tagFr, Guid.NewGuid()]);
        }

        Assert.Multiple(() =>
        {
            Assert.That(byFrTag.Select(a => a.Version.Node.Id), Is.EqualTo(new[] { article }));
            Assert.That(byEnTag, Is.Empty);
            Assert.That(byAny.Select(a => a.Version.Node.Id), Is.EqualTo(new[] { article }));
        });
    }

    [Test]
    public async Task FindCurrentDraftsWithoutRelation_InATranslationScope_UsesTheDefaultContainment()
    {
        var list = await ListAsync("A");
        var contained = await ArticleAsync("contained", list);
        // The translation's own copy lost its containment row; the default still places it in the list.
        await TranslateAsync(contained, d => d.Version.SetRelation(ListRelation, null, RelationKind.Containment));
        Guid frRoot;
        await using (var create = NewContext())
        using (_scope.Use(Fr))
        {
            var store = Articles(create);
            var root = new ArticleDTO { Body = "b", Version = new ContentVersion { Title = "fr root", Node = new ContentNode() } };
            await store.SaveDraftAsync(root, null);
            frRoot = root.Version.Node.Id;
        }

        await using var ctx = NewContext();
        List<ArticleDTO> roots;
        ContentPage<ArticleDTO> page;
        using (_scope.Use(Fr))
        {
            roots = await Articles(ctx).FindCurrentDraftsWithoutRelationAsync(ListRelation);
            page = await Articles(ctx).FindCurrentDraftsWithoutRelationPageAsync(ListRelation, 0, 10);
        }

        Assert.Multiple(() =>
        {
            Assert.That(roots.Select(a => a.Version.Node.Id), Is.EqualTo(new[] { frRoot }));
            Assert.That(page.Items.Select(a => a.Version.Node.Id), Is.EqualTo(new[] { frRoot }));
        });
    }

    [Test]
    public async Task CountCurrentDraftsByRelation_InATranslationScope_CountsTheDefaultContainmentAndOwnReferences()
    {
        var listA = await ListAsync("A");
        var listB = await ListAsync("B");
        var tagFr = Guid.NewGuid();
        var moved = await ArticleAsync("moved", listA);
        await TranslateAsync(moved, d => d.Version.SetRelation(TagRelation, tagFr, RelationKind.Reference));
        await MoveDefaultAsync(moved, listB);
        using (_scope.Use(Fr))
            await ArticleAsync("fr only", listA);

        await using var ctx = NewContext();
        Dictionary<Guid, int> lists;
        Dictionary<Guid, int> tags;
        using (_scope.Use(Fr))
        {
            lists = await Articles(ctx).CountCurrentDraftsByRelationAsync(ListRelation);
            tags = await Articles(ctx).CountCurrentDraftsByRelationAsync(TagRelation);
        }

        Assert.Multiple(() =>
        {
            Assert.That(lists, Is.EquivalentTo(new Dictionary<Guid, int> { [listA] = 1, [listB] = 1 }));
            Assert.That(tags, Is.EquivalentTo(new Dictionary<Guid, int> { [tagFr] = 1 }));
        });
    }

    [Test]
    public async Task FindRelated_TranslationChain_IncludesAVariantOnlyItem()
    {
        var list = await ListAsync("A");
        var both = await ArticleAsync("both", list, ordinal: 1);
        await TranslateAsync(both, publish: true);
        Guid frOnly;
        using (_scope.Use(Fr))
            frOnly = await ArticleAsync("fr only", list, ordinal: 0);

        await using var ctx = NewContext();
        var related = await Articles(ctx, new VariantReadContext(ContentReadMode.Published, Fr))
            .FindRelatedAsync(ListRelation, list);

        Assert.That(related.Select(a => (a.Version.Node.Id, a.Version.Culture)),
            Is.EqualTo(new[] { (frOnly, "fr"), (both, "fr") }));
    }

    [Test]
    public async Task FindRelated_Snapshot_MatchesTheCapturedVersionsOwnRows()
    {
        var listA = await ListAsync("A");
        var listB = await ListAsync("B");
        var article = await ArticleAsync("a", listA);
        await TranslateAsync(article, publish: true);
        Guid frVersion;
        await using (var lookup = NewContext())
            frVersion = (await Articles(lookup).GetAllVersionsAsync(article)).Single(v => v.Version.Culture == "fr"
                && v.Version.State == ContentVersionState.Published).VersionId;
        await MoveDefaultAsync(article, listB, publish: true);

        await using var ctx = NewContext();
        var snapshot = new SnapshotContext(new ContentReadSnapshot([article], [frVersion]));
        var inA = await Articles(ctx, snapshot).FindRelatedAsync(ListRelation, listA);

        Assert.That(inA.Select(a => a.Version.Node.Id), Is.EqualTo(new[] { article }),
            "a snapshot is matched as captured, not by today's default");
    }

    [Test]
    public async Task Visibility_AParentLiveOnlyInATranslation_KeepsItsChildrenVisible()
    {
        Guid frList;
        Guid frArticle;
        using (_scope.Use(Fr))
        {
            frList = await ListAsync("fr list");
            frArticle = await ArticleAsync("fr article", frList);
        }
        // A list whose default draft is unpublished while its translation is live.
        var draftList = await ListAsync("draft list", publish: false);
        await using (var translate = NewContext())
        {
            var lists = Lists(translate);
            await lists.CreateVariantAsync(draftList, Fr);
            using (_scope.Use(Fr))
                await lists.PublishAsync(draftList);
        }
        Guid underDraftList;
        using (_scope.Use(Fr))
            underDraftList = await ArticleAsync("under draft list", draftList);

        await using var ctx = NewContext();
        var fr = new VariantReadContext(ContentReadMode.Published, Fr);
        var store = Articles(ctx, fr);

        await using var defaultCtx = NewContext();
        var defaultOnly = await Articles(defaultCtx).GetAllAsync();

        Assert.Multiple(async () =>
        {
            Assert.That(await store.GetAsync(frArticle), Is.Not.Null);
            Assert.That(await store.GetAsync(underDraftList), Is.Not.Null);
            Assert.That(defaultOnly, Is.Empty, "the default-only chain reads neither the fr items nor their lists");
        });
    }

    [Test]
    public async Task Visibility_TheDefaultMovedAChildUnderAnUnpublishedParent_HidesTheTranslation()
    {
        var live = await ListAsync("live");
        var hidden = await ListAsync("hidden", publish: false);
        var article = await ArticleAsync("a", live);
        await TranslateAsync(article, publish: true);
        await MoveDefaultAsync(article, hidden, publish: true);

        await using var ctx = NewContext();
        var read = await Articles(ctx, new VariantReadContext(ContentReadMode.Published, Fr)).GetAsync(article);

        Assert.That(read, Is.Null, "containment is the default's, whatever the translation's own row says");
    }

    private sealed class SnapshotContext(ContentReadSnapshot snapshot) : IContentReadContext
    {
        public ContentReadMode Mode => ContentReadMode.Snapshot;
        public ContentVariantChain Variants { get; } = new([Fr]);
        public string Culture => Fr.Culture;
        public string Segment => Fr.Segment;
        public ContentReadSnapshot? Snapshot => snapshot;
    }
}
