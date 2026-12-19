using Microsoft.EntityFrameworkCore;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.ContentTypes;
using WebWayCMS.Data.Services.Variants;

namespace WebWayCMS.Data.Tests.Variants;

/// <summary>
/// Relation target reads in a translation: the rows the default variant owns come from the default version, and a
/// current-draft read falls back along the write variant's chain.
/// </summary>
[TestFixture]
public class ContentRelationsVariantTests
{
    private const string Parent = "Parent";
    private const string Ref = "Ref";
    private const string Layout = "config.Layout";
    private static readonly ContentVariant Fr = new("fr", string.Empty);
    private static readonly ContentVariant FrCa = new("fr-ca", string.Empty);

    private string _db = null!;

    [SetUp]
    public void SetUp() => _db = TestContexts.NewDb();

    private CmsDbContext NewContext() => TestContexts.Cms(_db);

    private ContentStore<ArticleDTO> Articles(ContentVariantScope scope)
        => TestStore.Create<ArticleDTO>(NewContext(), "articles", variantScope: scope);

    private static IContentTypeRegistry Registry()
    {
        var registry = Substitute.For<IContentTypeRegistry>();
        registry.Get("articles").Returns(new ContentTypeDescriptor("articles", typeof(ArticleDTO)));
        return registry;
    }

    private ContentRelations Relations(IContentReadContext? readContext = null, ContentVariantScope? scope = null)
        => new(CulturesContext(), readContext, variantScope: scope,
            invariants: new InvariantFieldMap([typeof(ArticleDTO)], [new InvariantRelation(typeof(ArticleDTO), Layout)]),
            contentTypes: Registry());

    private CmsDbContext CulturesContext()
    {
        var site = Substitute.For<WebWayCMS.Data.Services.Sites.ISiteContext>();
        site.SiteId.Returns(Guid.Empty);
        site.Cultures.Returns(
        [
            new WebWayCMS.Data.Services.Sites.SiteCultureInfo("en", true, 0),
            new WebWayCMS.Data.Services.Sites.SiteCultureInfo("fr", false, 1),
            new WebWayCMS.Data.Services.Sites.SiteCultureInfo("fr-ca", false, 2)
        ]);
        return new CmsDbContext(new Microsoft.EntityFrameworkCore.DbContextOptionsBuilder<CmsDbContext>()
            .UseInMemoryDatabase(_db)
            .ConfigureWarnings(w => w.Ignore(Microsoft.EntityFrameworkCore.Diagnostics.InMemoryEventId.TransactionIgnoredWarning))
            .ReplaceService<Microsoft.EntityFrameworkCore.Infrastructure.IModelCacheKeyFactory, CmsModelCacheKeyFactory>()
            .Options, ModuleModelExtension.Content, site);
    }

    /// <summary>
    /// An article published in the default (under list A, Ref → refEn, Layout → layoutA) and in fr (Ref → refFr), then
    /// moved to list B with Layout → layoutB in the default and republished there: the fr version's own rows still say
    /// A and layoutA.
    /// </summary>
    private async Task<(Guid Node, Guid ListB, Guid RefFr, Guid LayoutB)> TranslatedThenMovedAsync()
    {
        var (listA, listB, refEn, refFr, layoutA, layoutB) =
            (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var scope = new ContentVariantScope();
        var store = Articles(scope);
        var article = new ArticleDTO { Version = new ContentVersion { Title = "A", Node = new ContentNode() } };
        article.Version.SetRelation(Parent, listA, RelationKind.Containment);
        article.Version.SetRelation(Ref, refEn, RelationKind.Reference);
        article.Version.SetRelation(Layout, layoutA, RelationKind.Reference);
        await store.SaveDraftAsync(article, null);
        var nodeId = article.Version.Node.Id;
        await store.PublishAsync(nodeId);

        var baseline = (await store.GetCurrentDraftAsync(nodeId))!;
        using (scope.Use(Fr))
        {
            baseline.Version.SetRelation(Ref, refFr, RelationKind.Reference);
            await store.SaveDraftAsync(baseline, null);
            await store.PublishAsync(nodeId);
        }

        var draft = (await Articles(new ContentVariantScope()).GetCurrentDraftAsync(nodeId))!;
        draft.Version.SetRelation(Parent, listB, RelationKind.Containment);
        draft.Version.SetRelation(Layout, layoutB, RelationKind.Reference);
        var defaults = Articles(new ContentVariantScope());
        await defaults.SaveDraftAsync(draft, null);
        await defaults.PublishAsync(nodeId);
        return (nodeId, listB, refFr, layoutB);
    }

    [Test]
    public async Task GetTargetsAtReadContext_Translation_ReadsDefaultOwnedRowsFromTheDefault()
    {
        var (node, listB, refFr, layoutB) = await TranslatedThenMovedAsync();
        var relations = Relations(new VariantReadContext(ContentReadMode.Published, Fr, ContentVariant.Default));

        Assert.Multiple(async () =>
        {
            Assert.That(await relations.GetTargetsAtReadContextAsync(node, Parent), Is.EqualTo(new[] { listB }),
                "a containment moved in the default language is moved in fr");
            Assert.That(await relations.GetTargetsAtReadContextAsync(node, Layout), Is.EqualTo(new[] { layoutB }),
                "a registered invariant relation is the default's");
            Assert.That(await relations.GetTargetsAtReadContextAsync(node, Ref), Is.EqualTo(new[] { refFr }),
                "a reference varies per language");
        });
    }

    [Test]
    public async Task GetCurrentDraftTargets_Translation_ReadsDefaultOwnedRowsFromTheDefaultDraft()
    {
        var (node, listB, refFr, _) = await TranslatedThenMovedAsync();
        var scope = new ContentVariantScope();
        var relations = Relations(scope: scope);

        using (scope.Use(Fr))
        {
            Assert.Multiple(async () =>
            {
                Assert.That(await relations.GetCurrentDraftTargetsAsync(node, Parent), Is.EqualTo(new[] { listB }));
                Assert.That(await relations.GetCurrentDraftTargetAsync(node, Ref), Is.EqualTo(refFr));
            });
        }
    }

    [Test]
    public async Task GetCurrentDraftTarget_NoVersionInTheWriteVariant_FallsBackAlongItsChain()
    {
        var (node, listB, refFr, _) = await TranslatedThenMovedAsync();
        var zoneOwner = Guid.NewGuid();
        var zone = new ArticleDTO { Version = new ContentVersion { Title = "Zone", Node = new ContentNode() } };
        zone.Version.SetRelation("Owner", zoneOwner, RelationKind.Containment);
        await Articles(new ContentVariantScope()).SaveDraftAsync(zone, null);
        var scope = new ContentVariantScope();
        var relations = Relations(scope: scope);

        using (scope.Use(FrCa))
        {
            Assert.Multiple(async () =>
            {
                Assert.That(await relations.GetCurrentDraftTargetAsync(node, Ref), Is.EqualTo(refFr), "fr-ca reads fr's draft");
                Assert.That(await relations.GetCurrentDraftTargetAsync(node, Parent), Is.EqualTo(listB));
                Assert.That(await relations.GetCurrentDraftTargetAsync(zone.Version.Node.Id, "Owner"), Is.EqualTo(zoneOwner),
                    "a default-only node (a zone) is read in the default");
                Assert.That(await relations.GetCurrentDraftTargetAsync(Guid.NewGuid(), "Owner"), Is.Null);
            });
        }
    }

    [Test]
    public async Task GetTargetsAtReadContext_VariantOnlyNode_KeepsItsOwnRows()
    {
        var list = Guid.NewGuid();
        var scope = new ContentVariantScope();
        var store = Articles(scope);
        var article = new ArticleDTO { Version = new ContentVersion { Title = "fr only", Node = new ContentNode() } };
        article.Version.SetRelation(Parent, list, RelationKind.Containment);
        using (scope.Use(Fr))
        {
            await store.SaveDraftAsync(article, null);
            await store.PublishAsync(article.Version.Node.Id);
        }

        var relations = Relations(new VariantReadContext(ContentReadMode.Published, Fr, ContentVariant.Default));

        Assert.That(await relations.GetTargetsAtReadContextAsync(article.Version.Node.Id, Parent), Is.EqualTo(new[] { list }));
    }

    [Test]
    public async Task GetTargetsAtReadContext_Snapshot_PrefersTheCapturedDefaultVersion_ElseThePublishedOne()
    {
        var (node, listB, _, _) = await TranslatedThenMovedAsync();
        await using var ctx = NewContext();
        var versions = ctx.Set<ContentVersion>().Where(v => v.NodeId == node).ToList();
        var fr = versions.Single(v => v.Culture == "fr" && v.State == ContentVersionState.Published);
        var firstDefault = versions.Single(v => v.Culture == string.Empty && v.VersionNumber == 0);
        var oldList = firstDefault.Relations.Single(r => r.Name == Parent).TargetNodeId;

        var captured = Relations(new SnapshotContext(new ContentReadSnapshot([node], [fr.Id, firstDefault.Id]), Fr));
        var notCaptured = Relations(new SnapshotContext(new ContentReadSnapshot([node], [fr.Id]), Fr));

        Assert.Multiple(async () =>
        {
            Assert.That(await captured.GetTargetsAtReadContextAsync(node, Parent), Is.EqualTo(new[] { oldList }),
                "the entry captured the default version it rendered with");
            Assert.That(await notCaptured.GetTargetsAtReadContextAsync(node, Parent), Is.EqualTo(new[] { listB }),
                "with none captured, the published default");
        });
    }

    [Test]
    public async Task GetTargetsAtReadContext_TranslationWithNoDefaultTypeRegistered_StillOverlaysContainments()
    {
        var (node, listB, _, _) = await TranslatedThenMovedAsync();
        var relations = new ContentRelations(CulturesContext(),
            new VariantReadContext(ContentReadMode.Published, Fr, ContentVariant.Default));

        Assert.That(await relations.GetTargetsAtReadContextAsync(node, Parent), Is.EqualTo(new[] { listB }));
    }

    private sealed class SnapshotContext(ContentReadSnapshot snapshot, ContentVariant variant) : IContentReadContext
    {
        public ContentReadMode Mode => ContentReadMode.Snapshot;
        public ContentReadSnapshot? Snapshot => snapshot;
        public ContentVariantChain Variants { get; } = new([variant, ContentVariant.Default]);
        public string Culture => Variants.Entries[0].Culture;
        public string Segment => Variants.Entries[0].Segment;
    }
}
