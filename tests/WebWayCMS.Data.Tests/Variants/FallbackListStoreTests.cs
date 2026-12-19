using Microsoft.EntityFrameworkCore;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Data.Services.Variants;

namespace WebWayCMS.Data.Tests.Variants;

[TestFixture]
public class FallbackListStoreTests
{
    private const string ListRelation = "ListRelation";
    private string _db = null!;
    private ContentVariantScope _scope = null!;

    [SetUp]
    public void SetUp()
    {
        _db = TestContexts.NewDb();
        _scope = new ContentVariantScope();
    }

    private CmsDbContext NewContext()
    {
        var site = Substitute.For<ISiteContext>();
        site.SiteId.Returns(Guid.Empty);
        site.Cultures.Returns(
        [
            new SiteCultureInfo("en", true, 0),
            new SiteCultureInfo("fr", false, 1),
            new SiteCultureInfo("fr-ca", false, 2),
        ]);
        return new CmsDbContext(new DbContextOptionsBuilder<CmsDbContext>()
            .UseInMemoryDatabase(_db)
            .ConfigureWarnings(w => w.Ignore(Microsoft.EntityFrameworkCore.Diagnostics.InMemoryEventId.TransactionIgnoredWarning))
            .ReplaceService<Microsoft.EntityFrameworkCore.Infrastructure.IModelCacheKeyFactory, CmsModelCacheKeyFactory>()
            .Options, ModuleModelExtension.Content, site);
    }

    private ContentStore<ContentBlockDTO> Blocks(CmsDbContext ctx)
        => TestStore.Create<ContentBlockDTO>(ctx, "contentblocks", mode: ContentReadMode.Draft, variantScope: _scope);

    private ContentStore<ArticleDTO> Articles(CmsDbContext ctx)
        => TestStore.Create<ArticleDTO>(ctx, "articles", mode: ContentReadMode.Draft, variantScope: _scope);

    private static ContentBlockDTO Block(ContentNode node, string culture, string content, DateTime created, string segment = "")
    {
        var id = Guid.NewGuid();
        return new ContentBlockDTO
        {
            VersionId = id,
            Content = content,
            Version = new ContentVersion
            {
                Id = id,
                NodeId = node.Id,
                Node = node,
                VersionNumber = 0,
                Title = content,
                Slug = content,
                Culture = culture,
                Segment = segment,
                State = ContentVersionState.Draft,
                IsCurrentDraft = true,
                CreatedUtc = created,
            }
        };
    }

    private async Task<Guid> SeedBlocksAsync()
    {
        await using var ctx = NewContext();
        var now = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var a = new ContentNode { Id = Guid.NewGuid(), ContentTypeKey = "contentblocks" };
        var b = new ContentNode { Id = Guid.NewGuid(), ContentTypeKey = "contentblocks" };
        var d = new ContentNode { Id = Guid.NewGuid(), ContentTypeKey = "contentblocks" };
        var e = new ContentNode { Id = Guid.NewGuid(), ContentTypeKey = "contentblocks" };
        ctx.Set<ContentBlockDTO>().AddRange(
            Block(a, "", "enA", now),
            Block(a, "fr", "frA", now.AddMinutes(1)),
            Block(b, "", "enB", now.AddMinutes(2)),
            Block(d, "fr-ca", "frCaD", now.AddMinutes(3)),
            Block(e, "de", "deE", now.AddMinutes(4)));
        await ctx.SaveChangesAsync();
        return a.Id;
    }

    private static ArticleDTO Article(ContentNode node, string culture, Guid? parent, DateTime created)
    {
        var id = Guid.NewGuid();
        var article = new ArticleDTO
        {
            VersionId = id,
            Body = "b",
            Version = new ContentVersion
            {
                Id = id,
                NodeId = node.Id,
                Node = node,
                VersionNumber = 0,
                Title = culture + "-" + node.Id,
                Slug = "a" + node.Id,
                Culture = culture,
                State = ContentVersionState.Draft,
                IsCurrentDraft = true,
                CreatedUtc = created,
            }
        };
        if (parent.HasValue)
            article.Version.Relations.Add(new ContentRelation
            {
                Name = ListRelation,
                TargetNodeId = parent.Value,
                Kind = RelationKind.Containment
            });
        return article;
    }

    private async Task<(Guid Parent, Guid OtherParent)> SeedArticlesAsync()
    {
        await using var ctx = NewContext();
        var now = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var parent = Guid.NewGuid();
        var other = Guid.NewGuid();
        var translated = new ContentNode { Id = Guid.NewGuid(), ContentTypeKey = "articles" };
        var untranslated = new ContentNode { Id = Guid.NewGuid(), ContentTypeKey = "articles" };
        var frOnly = new ContentNode { Id = Guid.NewGuid(), ContentTypeKey = "articles" };
        var otherNode = new ContentNode { Id = Guid.NewGuid(), ContentTypeKey = "articles" };
        var root = new ContentNode { Id = Guid.NewGuid(), ContentTypeKey = "articles" };
        ctx.Set<ArticleDTO>().AddRange(
            Article(translated, "", parent, now),
            Article(translated, "fr", null, now.AddMinutes(1)),
            Article(untranslated, "", parent, now.AddMinutes(2)),
            Article(frOnly, "fr", parent, now.AddMinutes(3)),
            Article(otherNode, "", other, now.AddMinutes(4)),
            Article(root, "", null, now.AddMinutes(5)));
        await ctx.SaveChangesAsync();
        return (parent, other);
    }

    [Test]
    public async Task ChainLists_DefaultVariant_UseThePlainCurrentDraftReads()
    {
        await SeedBlocksAsync();
        await SeedArticlesAsync();

        await using var ctx = NewContext();
        var blocks = Blocks(ctx);
        var articles = Articles(ctx);

        var all = await blocks.GetAllCurrentDraftsInChainAsync();
        var page = await blocks.GetCurrentDraftsInChainPageAsync(0, 10);
        var relatedEmpty = await articles.FindCurrentDraftsRelatedToAnyInChainAsync(ListRelation, []);
        var related = await articles.FindCurrentDraftsRelatedToAnyInChainAsync(ListRelation, [Guid.NewGuid()]);
        var roots = await articles.FindCurrentDraftsWithoutRelationInChainPageAsync(ListRelation, 0, 10);

        Assert.Multiple(() =>
        {
            Assert.That(all.Select(b => b.Content), Is.EquivalentTo(new[] { "enA", "enB" }));
            Assert.That((page.Total, page.Items.Count), Is.EqualTo((2, 2)));
            Assert.That(relatedEmpty, Is.Empty);
            Assert.That(related, Is.Empty);
            Assert.That(roots.Total, Is.EqualTo(1));
        });
    }

    [Test]
    public async Task ChainLists_NonDefaultVariant_FallBackPerItem()
    {
        await SeedBlocksAsync();

        await using var ctx = NewContext();
        using (_scope.Use(new ContentVariant("fr-ca", string.Empty)))
        {
            var store = Blocks(ctx);
            var all = await store.GetAllCurrentDraftsInChainAsync();
            var first = await store.GetCurrentDraftsInChainPageAsync(0, 2);
            var rest = await store.GetCurrentDraftsInChainPageAsync(2, 2);

            Assert.Multiple(() =>
            {
                Assert.That(all.Select(b => b.Content), Is.EquivalentTo(new[] { "frA", "enB", "frCaD" }));
                Assert.That((first.Total, first.Items.Count, rest.Items.Count), Is.EqualTo((3, 2, 1)));
            });
        }
    }

    [Test]
    public async Task ChainLists_NonDefaultVariant_RelatedAndRootQueriesUseTheDefaultContainment()
    {
        var (parent, _) = await SeedArticlesAsync();

        await using var ctx = NewContext();
        using (_scope.Use(new ContentVariant("fr", string.Empty)))
        {
            var store = Articles(ctx);
            var related = await store.FindCurrentDraftsRelatedToAnyInChainAsync(ListRelation, [parent]);
            var relatedEmpty = await store.FindCurrentDraftsRelatedToAnyInChainAsync(ListRelation, []);
            var roots = await store.FindCurrentDraftsWithoutRelationInChainPageAsync(ListRelation, 0, 10);

            Assert.Multiple(() =>
            {
                Assert.That(related, Has.Count.EqualTo(3), "translated, untranslated and fr-only children");
                Assert.That(relatedEmpty, Is.Empty);
                Assert.That(roots.Total, Is.EqualTo(1), "only the item without a list relation is a root");
            });
        }
    }

    [Test]
    public async Task RelatedChainReads_DefaultVariant_UseThePlainCurrentDraftReads()
    {
        var (parent, _) = await SeedArticlesAsync();

        await using var ctx = NewContext();
        var store = Articles(ctx);

        var related = await store.FindCurrentDraftsRelatedInChainAsync(ListRelation, parent);
        var page = await store.FindCurrentDraftsRelatedInChainPageAsync(ListRelation, parent, 0, 10);

        Assert.Multiple(() =>
        {
            Assert.That(related, Has.Count.EqualTo(2), "the translated and untranslated children's own drafts");
            Assert.That(related.Select(r => r.Version.Culture), Is.All.EqualTo(""));
            Assert.That((page.Total, page.Items.Count), Is.EqualTo((2, 2)));
        });
    }

    [Test]
    public async Task RelatedChainReads_NonDefaultVariant_FallBackPerItem()
    {
        var (parent, _) = await SeedArticlesAsync();

        await using var ctx = NewContext();
        using (_scope.Use(new ContentVariant("fr", string.Empty)))
        {
            var store = Articles(ctx);

            var related = await store.FindCurrentDraftsRelatedInChainAsync(ListRelation, parent);
            var page = await store.FindCurrentDraftsRelatedInChainPageAsync(ListRelation, parent, 0, 2);
            var rest = await store.FindCurrentDraftsRelatedInChainPageAsync(ListRelation, parent, 2, 2);

            Assert.Multiple(() =>
            {
                Assert.That(related, Has.Count.EqualTo(3), "translated, untranslated (through its fallback) and fr-only");
                Assert.That(related.Select(r => r.Version.Culture), Is.EquivalentTo(new[] { "fr", "", "fr" }),
                    "the untranslated child shows the default draft, marked by its own culture");
                Assert.That((page.Total, page.Items.Count, rest.Items.Count), Is.EqualTo((3, 2, 1)));
            });
        }
    }

    [Test]
    public async Task ChainCount_DefaultVariant_CountsThePlainCurrentDrafts()
    {
        var (parent, _) = await SeedArticlesAsync();

        await using var ctx = NewContext();
        var store = Articles(ctx);

        var plain = await store.CountCurrentDraftsByRelationAsync(ListRelation, ct: default);
        var chained = await store.CountCurrentDraftsByRelationInChainAsync(ListRelation, ct: default);

        Assert.Multiple(() =>
        {
            Assert.That(plain.GetValueOrDefault(parent), Is.EqualTo(2), "the translated and untranslated children");
            Assert.That(chained.GetValueOrDefault(parent), Is.EqualTo(plain.GetValueOrDefault(parent)),
                "the default variant keeps the plain count");
        });
    }

    [Test]
    public async Task ChainCount_NonDefaultVariant_MatchesWhatTheChainReadListsShow()
    {
        var (parent, other) = await SeedArticlesAsync();

        await using var ctx = NewContext();
        using (_scope.Use(new ContentVariant("fr", string.Empty)))
        {
            var store = Articles(ctx);

            var counts = await store.CountCurrentDraftsByRelationInChainAsync(ListRelation, ct: default);

            Assert.Multiple(() =>
            {
                // The translated (fr), the untranslated (through its fallback) and the fr-only child all show on
                // the list's page, so the list's number must count all three — not 0 or 1.
                Assert.That(counts.GetValueOrDefault(parent), Is.EqualTo(3));
                Assert.That(counts.GetValueOrDefault(other), Is.EqualTo(1));
            });
        }
    }
}
