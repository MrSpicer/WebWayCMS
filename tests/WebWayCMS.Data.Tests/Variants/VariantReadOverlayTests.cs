using Microsoft.EntityFrameworkCore;

using NUnit.Framework;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.Variants;

namespace WebWayCMS.Data.Tests.Variants;

[TestFixture]
public class VariantReadOverlayTests
{
    private const string ArticleListRelation = "ArticleListId";
    private static readonly ContentVariant Fr = new("fr", string.Empty);
    private static readonly string BlobA = new('a', 64);
    private static readonly string BlobB = new('b', 64);

    private string _db = null!;

    [SetUp]
    public void SetUp() => _db = TestContexts.NewDb();

    private CmsDbContext NewContext() => TestContexts.Cms(_db);

    private static ContentStore<ImageDTO> Images(CmsDbContext ctx, IContentReadContext readContext, ContentVariantScope scope)
        => TestStore.Create<ImageDTO>(ctx, "images", variantScope: scope,
            invariants: new InvariantFieldMap([typeof(ImageDTO)]), readContext: readContext);

    private static ContentStore<ArticleDTO> Articles(CmsDbContext ctx, IContentReadContext readContext, ContentVariantScope scope)
        => TestStore.Create<ArticleDTO>(ctx, "articles", variantScope: scope, readContext: readContext);

    private async Task SeedBlobsAsync()
    {
        await using var ctx = NewContext();
        foreach (var hash in new[] { BlobA, BlobB })
        {
            ctx.Add(new MediaBlobDTO
            {
                Hash = hash,
                ContentType = "image/png",
                ByteLength = 1,
                OriginalFileName = hash + ".png",
                CreatedUtc = DateTime.UtcNow
            });
        }
        await ctx.SaveChangesAsync();
    }

    private async Task<Guid> DefaultImageAsync(ContentVariantScope scope)
    {
        await using var ctx = NewContext();
        var store = Images(ctx, new VariantReadContext(ContentReadMode.Published), scope);
        var image = new ImageDTO
        {
            BlobHash = BlobA,
            AltText = "en",
            Version = new ContentVersion { Title = "Image", Node = new ContentNode() }
        };
        await store.SaveDraftAsync(image, null);
        await store.PublishAsync(image.Version.Node.Id);
        return image.Version.Node.Id;
    }

    private async Task PublishVariantAsync(Guid nodeId, ContentVariantScope scope, Action<ImageDTO> edit)
    {
        await using var ctx = NewContext();
        var store = Images(ctx, new VariantReadContext(ContentReadMode.Published), scope);
        await store.CreateVariantAsync(nodeId, Fr);
        using (scope.Use(Fr))
        {
            var draft = (await store.GetCurrentDraftAsync(nodeId))!;
            edit(draft);
            await store.SaveDraftAsync(draft, null);
            await store.PublishAsync(nodeId);
        }
    }

    [Test]
    public async Task PublishedRead_OverlaysTheInvariantMemberFromTheDefaultVariant()
    {
        await SeedBlobsAsync();
        var scope = new ContentVariantScope();
        var nodeId = await DefaultImageAsync(scope);
        await PublishVariantAsync(nodeId, scope, draft =>
        {
            draft.BlobHash = BlobB;
            draft.AltText = "fr";
        });

        await using var ctx = NewContext();
        var read = Images(ctx, new VariantReadContext(ContentReadMode.Published, Fr), scope);
        var image = (await read.GetAsync(nodeId))!;

        Assert.Multiple(() =>
        {
            Assert.That(image.BlobHash, Is.EqualTo(BlobA), "the default variant owns the blob");
            Assert.That(image.AltText, Is.EqualTo("fr"), "the translation owns the alt text");
        });
    }

    [Test]
    public async Task DraftRead_OverlaysFromTheDefaultCurrentDraft()
    {
        await SeedBlobsAsync();
        var scope = new ContentVariantScope();
        var nodeId = await DefaultImageAsync(scope);
        await PublishVariantAsync(nodeId, scope, draft =>
        {
            draft.BlobHash = BlobB;
            draft.AltText = "fr";
        });

        await using var ctx = NewContext();
        // The admin draft read ignores the request's read mode: the overlay must use the default *current
        // draft*, not the default's published version.
        var read = Images(ctx, new VariantReadContext(ContentReadMode.Published, Fr), scope);
        ImageDTO image;
        using (scope.Use(Fr))
            image = (await read.GetCurrentDraftAsync(nodeId))!;

        Assert.Multiple(() =>
        {
            Assert.That(image.BlobHash, Is.EqualTo(BlobA));
            Assert.That(image.AltText, Is.EqualTo("fr"));
        });
    }

    [Test]
    public async Task SnapshotRead_OverlaysTheCapturedDefaultVersion_ElseThePublishedDefault()
    {
        await SeedBlobsAsync();
        var scope = new ContentVariantScope();
        var nodeId = await DefaultImageAsync(scope);
        await PublishVariantAsync(nodeId, scope, draft =>
        {
            draft.BlobHash = BlobB;
            draft.AltText = "fr";
        });

        Guid frVersionId;
        Guid defaultVersionId;
        await using (var ctx = NewContext())
        {
            var versions = await ctx.Set<ContentVersion>().AsNoTracking()
                .Where(v => v.NodeId == nodeId && v.State == ContentVersionState.Published)
                .ToListAsync();
            frVersionId = versions.Single(v => v.Culture == "fr").Id;
            defaultVersionId = versions.Single(v => v.Culture.Length == 0).Id;
        }

        await using var captured = NewContext();
        var both = new ChainSnapshotContext(
            new ContentReadSnapshot([nodeId], [frVersionId, defaultVersionId]), Fr);
        var withDefault = (await Images(captured, both, scope).GetAsync(nodeId))!;

        await using var only = NewContext();
        var withoutDefault = new ChainSnapshotContext(
            new ContentReadSnapshot([nodeId], [frVersionId]), Fr);
        var variantOnly = (await Images(only, withoutDefault, scope).GetAsync(nodeId))!;

        Assert.Multiple(() =>
        {
            Assert.That(withDefault.BlobHash, Is.EqualTo(BlobA));
            Assert.That(variantOnly.BlobHash, Is.EqualTo(BlobA),
                "a translation's history entry captures only its own versions: the published default is overlaid");
        });
    }

    [Test]
    public async Task SnapshotRead_PrefersTheCapturedDefaultVersion_OverThePublishedOne()
    {
        await SeedBlobsAsync();
        var scope = new ContentVariantScope();
        var nodeId = await DefaultImageAsync(scope);
        await PublishVariantAsync(nodeId, scope, draft => draft.AltText = "fr");

        Guid capturedDefault;
        Guid frVersionId;
        await using (var ctx = NewContext())
        {
            var versions = await ctx.Set<ContentVersion>().AsNoTracking()
                .Where(v => v.NodeId == nodeId && v.State == ContentVersionState.Published)
                .ToListAsync();
            capturedDefault = versions.Single(v => v.Culture.Length == 0).Id;
            frVersionId = versions.Single(v => v.Culture == "fr").Id;

            // The default moves on to another blob after the snapshot was taken.
            var store = Images(ctx, new VariantReadContext(ContentReadMode.Published), scope);
            var draft = (await store.GetCurrentDraftAsync(nodeId))!;
            draft.BlobHash = BlobB;
            await store.SaveDraftAsync(draft, null);
            await store.PublishAsync(nodeId);
        }

        await using var readCtx = NewContext();
        var snapshot = new ChainSnapshotContext(new ContentReadSnapshot([nodeId], [frVersionId, capturedDefault]), Fr);
        var image = (await Images(readCtx, snapshot, scope).GetAsync(nodeId))!;

        Assert.That(image.BlobHash, Is.EqualTo(BlobA));
    }

    [Test]
    public async Task CurrentDraftRead_InATranslationScope_OverlaysWhateverChainTheRequestResolved()
    {
        await SeedBlobsAsync();
        var scope = new ContentVariantScope();
        var nodeId = await DefaultImageAsync(scope);
        await PublishVariantAsync(nodeId, scope, draft =>
        {
            draft.BlobHash = BlobB;
            draft.AltText = "fr";
        });

        await using var ctx = NewContext();
        // The admin's request resolves the default-only chain; the variant switcher sets only the write scope.
        var read = Images(ctx, new VariantReadContext(ContentReadMode.Published), scope);
        ImageDTO image;
        using (scope.Use(Fr))
            image = (await read.GetCurrentDraftAsync(nodeId))!;

        Assert.Multiple(() =>
        {
            Assert.That(image.BlobHash, Is.EqualTo(BlobA));
            Assert.That(image.AltText, Is.EqualTo("fr"));
        });
    }

    [Test]
    public async Task Read_OverlaysARegisteredInvariantRelation_ButKeepsTheVaryingReferences()
    {
        const string Layout = "config.Layout";
        var scope = new ContentVariantScope();
        var map = new InvariantFieldMap([], [new InvariantRelation(typeof(ArticleDTO), Layout)]);
        var layoutA = Guid.NewGuid();
        var layoutB = Guid.NewGuid();
        var tagEn = Guid.NewGuid();
        var tagFr = Guid.NewGuid();
        Guid nodeId;

        await using (var ctx = NewContext())
        {
            var articles = TestStore.Create<ArticleDTO>(ctx, "articles", variantScope: scope, invariants: map,
                readContext: new VariantReadContext(ContentReadMode.Published));
            var article = new ArticleDTO { Body = "b", Version = new ContentVersion { Title = "en", Node = new ContentNode() } };
            article.Version.SetRelation(Layout, layoutA, RelationKind.Reference);
            article.Version.SetRelation("Tag", tagEn, RelationKind.Reference);
            await articles.SaveDraftAsync(article, null);
            await articles.PublishAsync(article.Version.Node.Id);
            nodeId = article.Version.Node.Id;

            await articles.CreateVariantAsync(nodeId, Fr);
            using (scope.Use(Fr))
            {
                var draft = (await articles.GetCurrentDraftAsync(nodeId))!;
                draft.Version.SetRelation(Layout, layoutB, RelationKind.Reference);
                draft.Version.SetRelation("Tag", tagFr, RelationKind.Reference);
                await articles.SaveDraftAsync(draft, null);
                await articles.PublishAsync(nodeId);
            }
        }

        await using var readCtx = NewContext();
        var read = TestStore.Create<ArticleDTO>(readCtx, "articles", variantScope: scope, invariants: map,
            readContext: new VariantReadContext(ContentReadMode.Published, Fr));
        var loaded = (await read.GetAsync(nodeId))!;

        Assert.Multiple(() =>
        {
            Assert.That(loaded.Version.TargetOf(Layout), Is.EqualTo(layoutA), "the default owns the layout");
            Assert.That(loaded.Version.TargetOf("Tag"), Is.EqualTo(tagFr), "a reference varies per variant");
        });
    }

    [Test]
    public async Task VariantOnlyNode_HasNoDefaultVersion_SoItsOwnValueStands()
    {
        await SeedBlobsAsync();
        var scope = new ContentVariantScope();
        await using var ctx = NewContext();
        var store = Images(ctx, new VariantReadContext(ContentReadMode.Published), scope);

        using (scope.Use(Fr))
        {
            var image = new ImageDTO
            {
                BlobHash = BlobB,
                AltText = "fr only",
                Version = new ContentVersion { Title = "Image", Node = new ContentNode() }
            };
            await store.SaveDraftAsync(image, null);
            await store.PublishAsync(image.Version.Node.Id);

            using var readCtx = NewContext();
            var read = Images(readCtx, new VariantReadContext(ContentReadMode.Published, Fr), scope);
            var loaded = (await read.GetAsync(image.Version.Node.Id))!;
            Assert.That(loaded.BlobHash, Is.EqualTo(BlobB));
        }
    }

    [Test]
    public async Task Read_OverlaysInvariantContainmentButKeepsTheZonePlacement()
    {
        var scope = new ContentVariantScope();
        Guid listA;
        Guid listB;
        Guid zoneA;
        Guid zoneB;
        Guid articleNodeId;

        await using (var ctx = NewContext())
        {
            var articles = Articles(ctx, new VariantReadContext(ContentReadMode.Published), scope);
            var listStore = TestStore.Create<ArticleListDTO>(ctx, "articlelists");
            var listDto = new ArticleListDTO { Version = new ContentVersion { Title = "A", Node = new ContentNode() } };
            await listStore.SaveDraftAsync(listDto, null);
            await listStore.PublishAsync(listDto.Version.Node.Id);
            listA = listDto.Version.Node.Id;

            var second = new ArticleListDTO { Version = new ContentVersion { Title = "B", Node = new ContentNode() } };
            await listStore.SaveDraftAsync(second, null);
            await listStore.PublishAsync(second.Version.Node.Id);
            listB = second.Version.Node.Id;

            zoneA = Guid.NewGuid();
            zoneB = Guid.NewGuid();

            var article = new ArticleDTO
            {
                Body = "b",
                Version = new ContentVersion { Title = "Article", Node = new ContentNode() }
            };
            article.Version.SetRelation(ArticleListRelation, listA, RelationKind.Containment);
            article.Version.SetRelation(ZoneRelations.Zone, zoneA, RelationKind.Containment);
            article.Version.SetRelation("Tag", Guid.NewGuid(), RelationKind.Reference);
            await articles.SaveDraftAsync(article, null);
            await articles.PublishAsync(article.Version.Node.Id);
            articleNodeId = article.Version.Node.Id;

            await articles.CreateVariantAsync(articleNodeId, Fr);
            using (scope.Use(Fr))
            {
                var draft = (await articles.GetCurrentDraftAsync(articleNodeId))!;
                draft.Version.SetRelation(ArticleListRelation, listB, RelationKind.Containment);
                draft.Version.SetRelation(ZoneRelations.Zone, zoneB, RelationKind.Containment);
                await articles.SaveDraftAsync(draft, null);
                await articles.PublishAsync(articleNodeId);
            }
        }

        await using var readCtx = NewContext();
        var read = Articles(readCtx, new VariantReadContext(ContentReadMode.Draft, Fr), scope);
        var loaded = (await read.GetAsync(articleNodeId))!;

        Assert.Multiple(() =>
        {
            Assert.That(loaded.Version.TargetOf(ArticleListRelation), Is.EqualTo(listA), "containment is invariant");
            Assert.That(loaded.Version.TargetOf(ZoneRelations.Zone), Is.EqualTo(zoneB), "zone placement varies per variant");
        });
    }

    [Test]
    public async Task ContainmentRelationQueries_ReadTheDefaultVariant_ButZoneQueriesReadTheEditedOne()
    {
        var scope = new ContentVariantScope();
        Guid listA;
        Guid articleNodeId;

        await using (var ctx = NewContext())
        {
            var listStore = TestStore.Create<ArticleListDTO>(ctx, "articlelists");
            var listDto = new ArticleListDTO { Version = new ContentVersion { Title = "A", Node = new ContentNode() } };
            await listStore.SaveDraftAsync(listDto, null);
            listA = listDto.Version.Node.Id;

            var articles = Articles(ctx, new VariantReadContext(ContentReadMode.Published), scope);
            var article = new ArticleDTO
            {
                Body = "b",
                Version = new ContentVersion { Title = "Article", Node = new ContentNode() }
            };
            article.Version.SetRelation(ArticleListRelation, listA, RelationKind.Containment);
            await articles.SaveDraftAsync(article, null);
            articleNodeId = article.Version.Node.Id;

            await articles.CreateVariantAsync(articleNodeId, Fr);
            using (scope.Use(Fr))
            {
                var draft = (await articles.GetCurrentDraftAsync(articleNodeId))!;
                draft.Version.SetRelation("Other", Guid.NewGuid(), RelationKind.Containment);
                await articles.SaveDraftAsync(draft, null);

                // Containment children are the default variant's, even while the fr variant is the write scope.
                var children = await articles.FindCurrentDraftsRelatedAsync(ArticleListRelation, listA);
                Assert.That(children.Select(c => c.Version.Node.Id), Does.Contain(articleNodeId));
            }
        }

        await using var ctx2 = NewContext();
        var store = Articles(ctx2, new VariantReadContext(ContentReadMode.Published), scope);
        using (scope.Use(Fr))
        {
            var frZones = await store.FindCurrentDraftsRelatedAsync(ZoneRelations.Zone, Guid.NewGuid());
            Assert.That(frZones, Is.Empty);
        }
    }


    [Test]
    public async Task FindRelatedAsync_MatchesDefaultContainment_ButReturnsTheTranslation()
    {
        var scope = new ContentVariantScope();
        Guid listA;
        Guid listB;
        Guid articleNodeId;

        await using (var ctx = NewContext())
        {
            var listStore = TestStore.Create<ArticleListDTO>(ctx, "articlelists");
            var first = new ArticleListDTO { Version = new ContentVersion { Title = "A", Node = new ContentNode() } };
            await listStore.SaveDraftAsync(first, null);
            await listStore.PublishAsync(first.Version.Node.Id);
            listA = first.Version.Node.Id;

            var second = new ArticleListDTO { Version = new ContentVersion { Title = "B", Node = new ContentNode() } };
            await listStore.SaveDraftAsync(second, null);
            await listStore.PublishAsync(second.Version.Node.Id);
            listB = second.Version.Node.Id;

            var articles = Articles(ctx, new VariantReadContext(ContentReadMode.Published), scope);
            var article = new ArticleDTO
            {
                Body = "b",
                Version = new ContentVersion { Title = "en", Node = new ContentNode() }
            };
            article.Version.SetRelation(ArticleListRelation, listA, RelationKind.Containment);
            await articles.SaveDraftAsync(article, null);
            await articles.PublishAsync(article.Version.Node.Id);
            articleNodeId = article.Version.Node.Id;

            await articles.CreateVariantAsync(articleNodeId, Fr);
            using (scope.Use(Fr))
            {
                var frDraft = (await articles.GetCurrentDraftAsync(articleNodeId))!;
                frDraft.Version.Title = "fr";
                await articles.SaveDraftAsync(frDraft, null);
                await articles.PublishAsync(articleNodeId);
            }

            var defaultDraft = (await articles.GetCurrentDraftAsync(articleNodeId))!;
            defaultDraft.Version.SetRelation(ArticleListRelation, listB, RelationKind.Containment);
            await articles.SaveDraftAsync(defaultDraft, null);
            await articles.PublishAsync(articleNodeId);
        }

        await using var publishedCtx = NewContext();
        var published = Articles(publishedCtx, new VariantReadContext(ContentReadMode.Published, Fr), scope);
        var inB = await published.FindRelatedAsync(ArticleListRelation, listB);
        var inA = await published.FindRelatedAsync(ArticleListRelation, listA);

        await using var draftCtx = NewContext();
        var draft = Articles(draftCtx, new VariantReadContext(ContentReadMode.Draft, Fr), scope);
        var draftInB = await draft.FindRelatedAsync(ArticleListRelation, listB);

        Assert.Multiple(() =>
        {
            Assert.That(inB.Select(a => (a.Version.Node.Id, a.Version.Title)), Is.EqualTo(new[] { (articleNodeId, "fr") }));
            Assert.That(inA, Is.Empty, "the default variant moved the article, so the old list has no members");
            Assert.That(draftInB.Select(a => a.Version.Title), Is.EqualTo(new[] { "fr" }));
        });
    }


    [Test]
    public async Task FindRelatedAsync_ZonePlacementReadsTheSelectedVariant()
    {
        var scope = new ContentVariantScope();
        var zoneA = Guid.NewGuid();
        var zoneB = Guid.NewGuid();
        Guid articleNodeId;

        await using (var ctx = NewContext())
        {
            var articles = Articles(ctx, new VariantReadContext(ContentReadMode.Draft), scope);
            var article = new ArticleDTO
            {
                Body = "b",
                Version = new ContentVersion { Title = "en", Node = new ContentNode() }
            };
            article.Version.SetRelation(ZoneRelations.Zone, zoneA, RelationKind.Containment);
            await articles.SaveDraftAsync(article, null);
            articleNodeId = article.Version.Node.Id;

            await articles.CreateVariantAsync(articleNodeId, Fr);
            using (scope.Use(Fr))
            {
                var frDraft = (await articles.GetCurrentDraftAsync(articleNodeId))!;
                frDraft.Version.SetRelation(ZoneRelations.Zone, zoneB, RelationKind.Containment);
                await articles.SaveDraftAsync(frDraft, null);
            }
        }

        await using var readCtx = NewContext();
        var read = Articles(readCtx, new VariantReadContext(ContentReadMode.Draft, Fr), scope);
        var inA = await read.FindRelatedAsync(ZoneRelations.Zone, zoneA);
        var inB = await read.FindRelatedAsync(ZoneRelations.Zone, zoneB);

        Assert.Multiple(() =>
        {
            Assert.That(inA, Is.Empty);
            Assert.That(inB.Select(a => a.Version.Node.Id), Is.EqualTo(new[] { articleNodeId }));
        });
    }


    [Test]
    public async Task PublishedRead_ASegmentOnlyVariant_AlsoOverlaysTheDefault()
    {
        await SeedBlobsAsync();
        var scope = new ContentVariantScope();
        var nodeId = await DefaultImageAsync(scope);
        var segment = new ContentVariant(string.Empty, "ab");

        await using (var ctx = NewContext())
        {
            var store = Images(ctx, new VariantReadContext(ContentReadMode.Published), scope);
            await store.CreateVariantAsync(nodeId, segment);
            using (scope.Use(segment))
            {
                var draft = (await store.GetCurrentDraftAsync(nodeId))!;
                draft.BlobHash = BlobB;
                draft.AltText = "test";
                await store.SaveDraftAsync(draft, null);
                await store.PublishAsync(nodeId);
            }
        }

        await using var readCtx = NewContext();
        var read = Images(readCtx, new VariantReadContext(ContentReadMode.Published, segment), scope);
        var image = (await read.GetAsync(nodeId))!;

        Assert.Multiple(() =>
        {
            Assert.That(image.BlobHash, Is.EqualTo(BlobA));
            Assert.That(image.AltText, Is.EqualTo("test"));
        });
    }

    private sealed class ChainSnapshotContext(ContentReadSnapshot snapshot, params ContentVariant[] variants) : IContentReadContext
    {
        public ContentReadMode Mode => ContentReadMode.Snapshot;
        public ContentVariantChain Variants { get; } = new(variants);
        public string Culture => Variants.Entries[0].Culture;
        public string Segment => Variants.Entries[0].Segment;
        public ContentReadSnapshot? Snapshot => snapshot;
    }
}
