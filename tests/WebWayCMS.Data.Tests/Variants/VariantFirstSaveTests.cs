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
    public async Task SaveDraftAsync_FirstSaveOfAVariant_ChecksTheDefaultDraftsVersion()
    {
        var nodeId = await CreateDefaultAsync(edits: 1);

        await using var ctx = NewContext();
        var scope = new ContentVariantScope();
        var store = TestStore.Create<ContentBlockDTO>(ctx, "contentblocks", variantScope: scope);
        var fallback = await store.GetCurrentDraftAsync(nodeId);

        ContentWriteResult result;
        using (scope.Use(Fr))
            result = await store.SaveDraftAsync(fallback!, expectedVersionNumber: fallback!.Version.VersionNumber - 1);

        Assert.Multiple(() =>
        {
            Assert.That(result.Success, Is.False);
            Assert.That(result.ErrorMessage, Is.EqualTo(ContentStore<ContentBlockDTO>.StaleVersionMessage));
        });
        using var check = NewContext();
        Assert.That(await check.Set<ContentVersion>().AnyAsync(v => v.NodeId == nodeId && v.Culture == "fr"), Is.False,
            "a refused first save leaves no variant behind");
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
}
