using Microsoft.EntityFrameworkCore;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.Lifecycle;
using WebWayCMS.Data.Services.Variants;

namespace WebWayCMS.Data.Tests.Variants;

/// <summary>The first save of a variant with no current draft starts it from the default's, inside the save.</summary>
[TestFixture]
public class VariantFirstSaveTests
{
    private string _db = null!;

    [SetUp]
    public void SetUp() => _db = TestContexts.NewDb();

    private CmsDbContext NewContext() => TestContexts.Cms(_db);

    private static ContentVariant Fr => new("fr", string.Empty);

    private async Task<Guid> CreateDefaultAsync(int edits = 0)
    {
        await using var ctx = NewContext();
        var store = TestStore.Create<ContentBlockDTO>(ctx, "contentblocks");
        var dto = new ContentBlockDTO
        {
            Content = "en",
            Version = new ContentVersion { Title = "T", Node = new ContentNode() }
        };
        await store.SaveDraftAsync(dto, null);
        var nodeId = dto.Version.Node!.Id;
        for (var i = 0; i < edits; i++)
        {
            var draft = await store.GetCurrentDraftAsync(nodeId);
            draft!.Content = $"en{i}";
            await store.SaveDraftAsync(draft, null);
        }
        return nodeId;
    }

    [Test]
    public async Task SaveDraftAsync_FirstSaveOfAVariant_StartsItFromTheDefaultsDraft()
    {
        var nodeId = await CreateDefaultAsync(edits: 2);

        await using var ctx = NewContext();
        var scope = new ContentVariantScope();
        var recorder = Substitute.For<IContentChangeRecorder>();
        var store = TestStore.Create<ContentBlockDTO>(ctx, "contentblocks", variantScope: scope, recorder: recorder);
        var fallback = await store.GetCurrentDraftAsync(nodeId);
        var defaultNumber = fallback!.Version.VersionNumber;

        ContentWriteResult result;
        using (scope.Use(Fr))
        {
            fallback!.Content = "fr";
            result = await store.SaveDraftAsync(fallback, expectedVersionNumber: defaultNumber);
        }

        Assert.That(result.Success, Is.True);
        using var check = NewContext();
        var versions = await check.Set<ContentVersion>().AsNoTracking().Where(v => v.NodeId == nodeId).ToListAsync();
        var fr = versions.Single(v => v.Culture == "fr");
        var defaultDraft = versions.Single(v => v.Culture == string.Empty && v.IsCurrentDraft);
        Assert.Multiple(() =>
        {
            Assert.That(fr.VersionNumber, Is.EqualTo(0));
            Assert.That(fr.IsCurrentDraft, Is.True);
            Assert.That(fr.ChangeNote, Is.EqualTo(ContentStore<ContentBlockDTO>.VariantCreatedNote));
            Assert.That(defaultDraft.VersionNumber, Is.EqualTo(defaultNumber), "the default's draft stays its current draft");
        });
        await recorder.Received(1).RecordAsync(
            Arg.Is<ContentChange>(c => c.Kind == ContentChangeKind.Created && c.Variant == Fr), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task SaveDraftAsync_FirstSaveOfAVariant_IgnoresTheBaselinesVersion()
    {
        // The default draft moved on (another tab) since the translation form loaded: the translation still starts.
        var nodeId = await CreateDefaultAsync(edits: 1);

        await using var ctx = NewContext();
        var scope = new ContentVariantScope();
        var store = TestStore.Create<ContentBlockDTO>(ctx, "contentblocks", variantScope: scope);
        var fallback = await store.GetCurrentDraftAsync(nodeId);

        ContentWriteResult result;
        using (scope.Use(Fr))
            result = await store.SaveDraftAsync(fallback!, expectedVersionNumber: fallback!.Version.VersionNumber - 1);

        Assert.That(result.Success, Is.True);
        using var check = NewContext();
        Assert.That(await check.Set<ContentVersion>().AnyAsync(v => v.NodeId == nodeId && v.Culture == "fr"), Is.True);
    }

    [Test]
    public async Task SaveDraftAsync_FirstSaveAfterADeletedVariant_CountsOnFromItsOldVersions()
    {
        var nodeId = await CreateDefaultAsync();

        await using (var seed = NewContext())
        {
            var node = await seed.Set<ContentNode>().FirstAsync(n => n.Id == nodeId);
            seed.Set<ContentBlockDTO>().Add(new ContentBlockDTO
            {
                Content = "old fr",
                Version = new ContentVersion
                {
                    Node = node, NodeId = nodeId, Culture = "fr", Segment = string.Empty, Title = "T",
                    VersionNumber = 4, State = ContentVersionState.Archived, IsCurrentDraft = false,
                }
            });
            await seed.SaveChangesAsync();
        }

        await using var ctx = NewContext();
        var scope = new ContentVariantScope();
        var store = TestStore.Create<ContentBlockDTO>(ctx, "contentblocks", variantScope: scope);
        var fallback = await store.GetCurrentDraftAsync(nodeId);

        using (scope.Use(Fr))
            Assert.That((await store.SaveDraftAsync(fallback!, null)).Success, Is.True);

        using var check = NewContext();
        var fr = await check.Set<ContentVersion>().AsNoTracking().SingleAsync(v => v.NodeId == nodeId && v.Culture == "fr" && v.IsCurrentDraft);
        Assert.That(fr.VersionNumber, Is.EqualTo(5));
    }

    [Test]
    public async Task SaveDraftAsync_VariantOfAMissingNode_IsNotFound()
    {
        await using var ctx = NewContext();
        var scope = new ContentVariantScope();
        var store = TestStore.Create<ContentBlockDTO>(ctx, "contentblocks", variantScope: scope);
        var orphan = new ContentBlockDTO
        {
            Content = "x",
            Version = new ContentVersion { Title = "T", Node = new ContentNode { Id = Guid.NewGuid() } }
        };

        ContentWriteResult result;
        using (scope.Use(Fr))
            result = await store.SaveDraftAsync(orphan, null);

        Assert.That(result.Success, Is.False);
    }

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
        return new CmsDbContext(new DbContextOptionsBuilder<CmsDbContext>()
            .UseInMemoryDatabase(_db)
            .ConfigureWarnings(w => w.Ignore(Microsoft.EntityFrameworkCore.Diagnostics.InMemoryEventId.TransactionIgnoredWarning))
            .ReplaceService<Microsoft.EntityFrameworkCore.Infrastructure.IModelCacheKeyFactory, CmsModelCacheKeyFactory>()
            .Options, ModuleModelExtension.Content, site);
    }

    private static ContentVariant FrCa => new("fr-ca", string.Empty);

    /// <summary>Saves <paramref name="edits"/> + 1 versions of <paramref name="nodeId"/> in fr (numbered 0…edits).</summary>
    private async Task SaveFrAsync(Guid nodeId, int edits)
    {
        await using var ctx = CulturesContext();
        var scope = new ContentVariantScope();
        var store = TestStore.Create<ContentBlockDTO>(ctx, "contentblocks", variantScope: scope);
        var baseline = await store.GetCurrentDraftAsync(nodeId);
        using (scope.Use(Fr))
        {
            for (var i = 0; i <= edits; i++)
            {
                var draft = i == 0 ? baseline : await store.GetCurrentDraftAsync(nodeId);
                draft!.Content = $"fr{i}";
                Assert.That((await store.SaveDraftAsync(draft, null)).Success, Is.True);
            }
        }
    }

    /// <summary>A form's post: a fresh entity naming no variant.</summary>
    private static ContentBlockDTO FreshPost(Guid nodeId, string content)
        => new() { Content = content, Version = new ContentVersion { Title = "T", Node = new ContentNode { Id = nodeId } } };

    [Test]
    public async Task SaveDraftAsync_FirstRegionalSaveOfAFreshEntity_StartsFromTheParentCulturesDraft()
    {
        var nodeId = await CreateDefaultAsync(edits: 1);
        await SaveFrAsync(nodeId, edits: 4);

        await using var ctx = CulturesContext();
        var scope = new ContentVariantScope();
        var store = TestStore.Create<ContentBlockDTO>(ctx, "contentblocks", variantScope: scope);
        ContentWriteResult result;
        ContentWriteResult second;
        using (scope.Use(FrCa))
        {
            // The form of a translation not started yet expects no version of its own.
            result = await store.SaveDraftAsync(FreshPost(nodeId, "fr-ca"), ContentVariant.NotStartedVersionNumber);
            // Another tab's form of the same new translation: fr-ca now has a draft of its own, so it is stale.
            second = await store.SaveDraftAsync(FreshPost(nodeId, "fr-ca 2"), ContentVariant.NotStartedVersionNumber);
        }

        using var check = NewContext();
        var versions = await check.Set<ContentVersion>().AsNoTracking().Where(v => v.NodeId == nodeId).ToListAsync();
        Assert.Multiple(() =>
        {
            Assert.That(result.Success, Is.True);
            Assert.That(second.ErrorMessage, Is.EqualTo(ContentStore<ContentBlockDTO>.StaleVersionMessage));
            Assert.That(versions.Single(v => v.Culture == "fr-ca").IsCurrentDraft, Is.True);
        });
    }

    [Test]
    public async Task SaveDraftAsync_FirstRegionalSaveOfAnItemOnlyInTheParentCulture_StartsFromIt()
    {
        // An item that exists only in fr (the default variant has no version).
        Guid nodeId;
        await using (var seed = CulturesContext())
        {
            var scope = new ContentVariantScope();
            var store = TestStore.Create<ContentBlockDTO>(seed, "contentblocks", variantScope: scope);
            var dto = new ContentBlockDTO { Content = "fr", Version = new ContentVersion { Title = "T", Node = new ContentNode() } };
            using (scope.Use(Fr))
                await store.SaveDraftAsync(dto, null);
            nodeId = dto.Version.Node!.Id;
        }

        await using var ctx = CulturesContext();
        var writeScope = new ContentVariantScope();
        var writer = TestStore.Create<ContentBlockDTO>(ctx, "contentblocks", variantScope: writeScope);
        ContentWriteResult result;
        using (writeScope.Use(FrCa))
            result = await writer.SaveDraftAsync(FreshPost(nodeId, "fr-ca"), expectedVersionNumber: 0);

        Assert.That(result.Success, Is.True, result.ErrorMessage);
    }
}
