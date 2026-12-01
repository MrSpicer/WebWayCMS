using Microsoft.EntityFrameworkCore;

using NUnit.Framework;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;

namespace WebWayCMS.Data.Tests;

[TestFixture]
public class ContentRelationsReadContextTests
{
    private string _db = null!;

    [SetUp]
    public void SetUp() => _db = TestContexts.NewDb();

    private ContentStore<ArticleDTO> Articles() => TestStore.Create<ArticleDTO>(TestContexts.Cms(_db), "articles");

    /// <summary>
    /// A published article relating "Topic" to <paramref name="published"/>, whose current draft relates it to
    /// <paramref name="draft"/> instead.
    /// </summary>
    private async Task<Guid> ArticleAsync(Guid[] published, Guid[]? draft = null)
    {
        var article = new ArticleDTO { Version = new ContentVersion { Title = "a", Node = new ContentNode() } };
        article.Version.SetRelations("Topic", published, RelationKind.Reference);
        await Articles().SaveDraftAsync(article, null);
        await Articles().PublishAsync(article.Version.Node.Id);

        if (draft != null)
        {
            var current = (await Articles().GetCurrentDraftAsync(article.Version.Node.Id))!;
            var edited = current with { Version = current.Version with { } };
            edited.Version.SetRelations("Topic", draft, RelationKind.Reference);
            await Articles().SaveDraftAsync(edited, null);
        }
        return article.Version.Node.Id;
    }

    [Test]
    public async Task GetTargetsAtReadContext_Published_ReadsPublishedVersionByOrdinal()
    {
        Guid[] published = [Guid.NewGuid(), Guid.NewGuid()];
        var source = await ArticleAsync(published, draft: [Guid.NewGuid()]);

        var targets = await new ContentRelations(TestContexts.Cms(_db), new TestReadContext(ContentReadMode.Published))
            .GetTargetsAtReadContextAsync(source, "Topic");

        Assert.That(targets, Is.EqualTo(published));
    }

    [Test]
    public async Task GetTargetsAtReadContext_Draft_ReadsCurrentDraft()
    {
        Guid[] draft = [Guid.NewGuid()];
        var source = await ArticleAsync([Guid.NewGuid()], draft);

        var targets = await new ContentRelations(TestContexts.Cms(_db), new TestReadContext(ContentReadMode.Draft))
            .GetTargetsAtReadContextAsync(source, "Topic");

        Assert.That(targets, Is.EqualTo(draft));
    }

    [Test]
    public async Task GetTargetsAtReadContext_UnknownRelationOrNode_IsEmpty()
    {
        var source = await ArticleAsync([Guid.NewGuid()]);
        var relations = new ContentRelations(TestContexts.Cms(_db), new TestReadContext(ContentReadMode.Published));

        Assert.Multiple(async () =>
        {
            Assert.That(await relations.GetTargetsAtReadContextAsync(source, "Other"), Is.Empty);
            Assert.That(await relations.GetTargetsAtReadContextAsync(Guid.NewGuid(), "Topic"), Is.Empty);
        });
    }

    [Test]
    public async Task GetTargetsAtReadContext_DeletedNode_IsEmpty()
    {
        var source = await ArticleAsync([Guid.NewGuid()]);
        await using (var ctx = TestContexts.Cms(_db))
        {
            var node = await ctx.Set<ContentNode>().SingleAsync(n => n.Id == source);
            node.IsDeleted = true;
            await ctx.SaveChangesAsync();
        }

        var targets = await new ContentRelations(TestContexts.Cms(_db), new TestReadContext(ContentReadMode.Published))
            .GetTargetsAtReadContextAsync(source, "Topic");

        Assert.That(targets, Is.Empty);
    }

    [Test]
    public async Task GetTargetsAtReadContext_Published_GoesThroughTheReadCache()
    {
        var source = await ArticleAsync([Guid.NewGuid()]);
        var cache = new FakeContentReadCache();
        var relations = new ContentRelations(TestContexts.Cms(_db), new TestReadContext(ContentReadMode.Published), cache);

        var first = await relations.GetTargetsAtReadContextAsync(source, "Topic");
        var second = await relations.GetTargetsAtReadContextAsync(source, "Topic");

        Assert.Multiple(() =>
        {
            Assert.That(second, Is.EqualTo(first));
            Assert.That(cache.FactoryCalls, Is.EqualTo(1));
            Assert.That(cache.Keys, Is.EqualTo(new[] { $"relations:{source}:Topic::" }));
        });
    }

    [Test]
    public async Task GetTargetsAtReadContext_DraftOrOpenTransaction_BypassesTheReadCache()
    {
        var source = await ArticleAsync([Guid.NewGuid()]);
        var cache = new FakeContentReadCache();

        await new ContentRelations(TestContexts.Cms(_db), new TestReadContext(ContentReadMode.Draft), cache)
            .GetTargetsAtReadContextAsync(source, "Topic");
        var inTransaction = await new ContentRelations(TestContexts.CmsInTransaction(_db), new TestReadContext(ContentReadMode.Published), cache)
            .GetTargetsAtReadContextAsync(source, "Topic");

        Assert.Multiple(() =>
        {
            Assert.That(inTransaction, Has.Count.EqualTo(1));
            Assert.That(cache.Keys, Is.Empty);
        });
    }

    [Test]
    public async Task GetCurrentDraftTargets_ReadsEveryTargetOfTheCurrentDraft_ByOrdinal()
    {
        Guid[] draft = [Guid.NewGuid(), Guid.NewGuid()];
        var source = await ArticleAsync([Guid.NewGuid()], draft);
        var relations = new ContentRelations(TestContexts.Cms(_db));

        Assert.Multiple(async () =>
        {
            Assert.That(await relations.GetCurrentDraftTargetsAsync(source, "Topic"), Is.EqualTo(draft));
            Assert.That(await relations.GetCurrentDraftTargetsAsync(source, "Other"), Is.Empty);
            Assert.That(await relations.GetCurrentDraftTargetsAsync(Guid.NewGuid(), "Topic"), Is.Empty);
        });
    }

    [Test]
    public void GetTargetsAtReadContext_NoReadContext_Throws()
    {
        Assert.That(() => new ContentRelations(TestContexts.Cms(_db)).GetTargetsAtReadContextAsync(Guid.NewGuid(), "Topic"),
            Throws.InvalidOperationException);
    }

    [Test]
    public void GetTargetsAtReadContext_NullRelation_Throws()
    {
        Assert.That(() => new ContentRelations(TestContexts.Cms(_db), new TestReadContext(ContentReadMode.Published))
            .GetTargetsAtReadContextAsync(Guid.NewGuid(), null!), Throws.ArgumentNullException);
    }

    [Test]
    public async Task AtReadContext_Versions_MatchesTheContentTypeOverload()
    {
        var source = await ArticleAsync([Guid.NewGuid()], draft: [Guid.NewGuid()]);
        await using var ctx = TestContexts.Cms(_db);

        foreach (var mode in new[] { ContentReadMode.Published, ContentReadMode.Draft })
        {
            var read = new TestReadContext(mode);
            var versions = await ctx.Set<ContentVersion>().AsNoTracking().AtReadContext(read)
                .Where(v => v.NodeId == source).Select(v => v.Id).ToListAsync();
            var typed = await ctx.Set<ArticleDTO>().AsNoTracking().AtReadContext(read)
                .Where(a => a.Version.NodeId == source).Select(a => a.VersionId).ToListAsync();

            Assert.Multiple(() =>
            {
                Assert.That(versions, Has.Count.EqualTo(1), mode.ToString());
                Assert.That(versions, Is.EqualTo(typed), mode.ToString());
            });
        }
    }

    [Test]
    public async Task AtReadContext_Versions_Snapshot_ReadsCapturedVersion()
    {
        var source = await ArticleAsync([Guid.NewGuid()], draft: [Guid.NewGuid()]);
        await using var ctx = TestContexts.Cms(_db);
        var draftId = await ctx.Set<ContentVersion>().Where(v => v.NodeId == source && v.IsCurrentDraft).Select(v => v.Id).SingleAsync();

        var read = await ctx.Set<ContentVersion>().AsNoTracking()
            .AtReadContext(new SnapshotContext(new ContentReadSnapshot([source], [draftId])))
            .Where(v => v.NodeId == source).Select(v => v.Id).ToListAsync();

        Assert.That(read, Is.EqualTo(new[] { draftId }));
    }

    [Test]
    public void AtReadContext_NullContext_Throws()
    {
        using var ctx = TestContexts.Cms(_db);
        Assert.That(() => ctx.Set<ContentVersion>().AtReadContext(null!), Throws.ArgumentNullException);
    }

    [Test]
    public void ParameterReplacer_LeavesOtherParametersAlone()
    {
        var from = System.Linq.Expressions.Expression.Parameter(typeof(int), "a");
        var other = System.Linq.Expressions.Expression.Parameter(typeof(int), "b");
        var to = System.Linq.Expressions.Expression.Constant(1);

        var visited = new ContentQueryExtensions.ParameterReplacer(from, to)
            .Visit(System.Linq.Expressions.Expression.Add(from, other));

        Assert.That(visited.ToString(), Is.EqualTo("(1 + b)"));
    }

    private sealed class SnapshotContext(ContentReadSnapshot snapshot) : IContentReadContext
    {
        public ContentReadMode Mode => ContentReadMode.Snapshot;
        public string Culture => string.Empty;
        public string Segment => string.Empty;
        public ContentReadSnapshot? Snapshot => snapshot;
    }
}
