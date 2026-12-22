using Microsoft.EntityFrameworkCore;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.Lifecycle;
using WebWayCMS.Data.Services.Variants;

namespace WebWayCMS.Data.Tests.Variants;

[TestFixture]
public class VariantContentStoreTests
{
    private string _db = null!;

    [SetUp]
    public void SetUp() => _db = TestContexts.NewDb();

    private CmsDbContext NewContext() => TestContexts.Cms(_db);

    private static ContentVariant Fr => new("fr", string.Empty);

    private static ContentBlockDTO NewBlock(string content = "c", string title = "T")
        => new()
        {
            Content = content,
            Version = new ContentVersion { Title = title, Node = new ContentNode() }
        };

    private async Task<Guid> CreateDefaultPublishedAsync()
    {
        await using var ctx = NewContext();
        var store = TestStore.Create<ContentBlockDTO>(ctx, "contentblocks");
        var dto = NewBlock();
        await store.SaveDraftAsync(dto, null);
        await store.PublishAsync(dto.Version.Node!.Id);
        return dto.Version.Node.Id;
    }

    [Test]
    public async Task CreateVariantAsync_FromTheDefaultCurrentDraft_CreatesTheVariantDraft()
    {
        var nodeId = await CreateDefaultPublishedAsync();

        await using var ctx = NewContext();
        var scope = new ContentVariantScope();
        var store = TestStore.Create<ContentBlockDTO>(ctx, "contentblocks", variantScope: scope);

        var result = await store.CreateVariantAsync(nodeId, Fr);

        Assert.Multiple(() =>
        {
            Assert.That(result.Success, Is.True);
            Assert.That(result.NodeId, Is.EqualTo(nodeId));
        });

        var variant = await ctx.Set<ContentVersion>().AsNoTracking()
            .InVariant(Fr).FirstAsync(v => v.NodeId == nodeId && v.IsCurrentDraft);
        Assert.Multiple(() =>
        {
            Assert.That(variant.Culture, Is.EqualTo("fr"));
            Assert.That(variant.VersionNumber, Is.EqualTo(0));
            Assert.That(variant.ChangeNote, Is.EqualTo("Variant created"));
        });
    }

    [Test]
    public async Task CreateVariantAsync_Existing_ReturnsTheExistingDraft()
    {
        var nodeId = await CreateDefaultPublishedAsync();

        await using var ctx = NewContext();
        var store = TestStore.Create<ContentBlockDTO>(ctx, "contentblocks");
        var first = await store.CreateVariantAsync(nodeId, Fr);
        var second = await store.CreateVariantAsync(nodeId, Fr);

        Assert.That(second.VersionId, Is.EqualTo(first.VersionId));
    }

    [Test]
    public async Task CreateVariantAsync_FromAChosenVersion_UsesThatVersion()
    {
        var nodeId = await CreateDefaultPublishedAsync();

        await using var ctx = NewContext();
        var store = TestStore.Create<ContentBlockDTO>(ctx, "contentblocks");
        var historical = await ctx.Set<ContentVersion>().AsNoTracking()
            .DefaultVariant().FirstAsync(v => v.NodeId == nodeId);

        var result = await store.CreateVariantAsync(nodeId, Fr, historical.Id);

        Assert.That(result.Success, Is.True);
        using var check = NewContext();
        var variant = await check.Set<ContentVersion>().AsNoTracking()
            .InVariant(Fr).FirstAsync(v => v.NodeId == nodeId);
        Assert.That(variant.ChangeNote, Is.EqualTo($"Variant created from version {historical.VersionNumber}"));
    }

    [Test]
    public async Task CreateVariantAsync_DefaultVariant_IsRefused()
    {
        var nodeId = await CreateDefaultPublishedAsync();

        await using var ctx = NewContext();
        var store = TestStore.Create<ContentBlockDTO>(ctx, "contentblocks");

        var result = await store.CreateVariantAsync(nodeId, ContentVariant.Default);

        Assert.That(result.Success, Is.False);
    }

    [Test]
    public async Task CreateVariantAsync_NoSource_ReturnsNotFound()
    {
        await using var ctx = NewContext();
        var store = TestStore.Create<ContentBlockDTO>(ctx, "contentblocks");

        var result = await store.CreateVariantAsync(Guid.NewGuid(), Fr);

        Assert.That(result.Success, Is.False);
    }

    [Test]
    public async Task SaveDraftAsync_OverlongSegment_IsRefusedWithoutWriting()
    {
        var nodeId = await CreateDefaultPublishedAsync();

        await using var ctx = NewContext();
        var scope = new ContentVariantScope();
        var store = TestStore.Create<ContentBlockDTO>(ctx, "contentblocks", variantScope: scope);
        var draft = await store.GetCurrentDraftAsync(nodeId);
        ContentWriteResult result;
        using (scope.Use(new ContentVariant("fr", new string('x', 65))))
            result = await store.SaveDraftAsync(draft!, null);

        Assert.Multiple(() =>
        {
            Assert.That(result.Success, Is.False);
            Assert.That(result.ErrorMessage, Is.EqualTo(ContentSegments.TooLongMessage));
        });
        using var check = NewContext();
        Assert.That(await check.Set<ContentVersion>().AnyAsync(v => v.NodeId == nodeId && v.Segment.Length > 0), Is.False);
    }

    [Test]
    public async Task CreateVariantAsync_OverlongSegment_IsRefusedWithoutWriting()
    {
        var nodeId = await CreateDefaultPublishedAsync();

        await using var ctx = NewContext();
        var store = TestStore.Create<ContentBlockDTO>(ctx, "contentblocks");

        var result = await store.CreateVariantAsync(nodeId, new ContentVariant("fr", new string('x', 65)));

        Assert.Multiple(() =>
        {
            Assert.That(result.Success, Is.False);
            Assert.That(result.ErrorMessage, Is.EqualTo(ContentSegments.TooLongMessage));
        });
        using var check = NewContext();
        Assert.That(await check.Set<ContentVersion>().AnyAsync(v => v.NodeId == nodeId && v.Segment.Length > 0), Is.False);
    }

    [Test]
    public async Task SaveDraft_WithAVariantScope_StampsTheVariant()
    {
        var nodeId = await CreateDefaultPublishedAsync();

        await using var ctx = NewContext();
        var scope = new ContentVariantScope();
        var store = TestStore.Create<ContentBlockDTO>(ctx, "contentblocks", variantScope: scope);
        await store.CreateVariantAsync(nodeId, Fr);

        var draft = await store.GetCurrentDraftAsync(nodeId);
        using (scope.Use(Fr))
        {
            draft!.Content = "fr";
            var save = await store.SaveDraftAsync(draft, null);
            Assert.That(save.Success, Is.True);
        }

        using var check = NewContext();
        var latest = await check.Set<ContentVersion>().AsNoTracking()
            .InVariant(Fr).OrderByDescending(v => v.VersionNumber)
            .FirstAsync(v => v.NodeId == nodeId);
        Assert.Multiple(() =>
        {
            Assert.That(latest.Culture, Is.EqualTo("fr"));
            Assert.That(latest.VersionNumber, Is.EqualTo(1));
            Assert.That(latest.IsCurrentDraft, Is.True);
        });
    }

    [Test]
    public async Task PublishAsync_InAVariantScope_PublishesOnlyThatVariant()
    {
        var nodeId = await CreateDefaultPublishedAsync();

        await using var ctx = NewContext();
        var scope = new ContentVariantScope();
        var store = TestStore.Create<ContentBlockDTO>(ctx, "contentblocks", variantScope: scope);
        await store.CreateVariantAsync(nodeId, Fr);

        using (scope.Use(Fr))
        {
            var publish = await store.PublishAsync(nodeId);
            Assert.That(publish.Success, Is.True);

            var ids = await store.GetPublishedNodeIdsAsync();
            Assert.That(ids, Does.Contain(nodeId));
        }

        using var check = NewContext();
        var published = await check.Set<ContentVersion>().AsNoTracking()
            .Where(v => v.NodeId == nodeId && v.State == ContentVersionState.Published)
            .ToListAsync();
        Assert.Multiple(() =>
        {
            Assert.That(published, Has.Count.EqualTo(2));
            Assert.That(published.Select(v => v.Culture), Is.EquivalentTo(["", "fr"]));
        });
    }

    [Test]
    public async Task RestoreAsync_RestoresWithinTheVersionsOwnVariant()
    {
        var nodeId = await CreateDefaultPublishedAsync();

        await using var ctx = NewContext();
        var scope = new ContentVariantScope();
        var store = TestStore.Create<ContentBlockDTO>(ctx, "contentblocks", variantScope: scope);
        await store.CreateVariantAsync(nodeId, Fr);
        var first = await ctx.Set<ContentVersion>().AsNoTracking()
            .InVariant(Fr).FirstAsync(v => v.NodeId == nodeId && v.IsCurrentDraft);
        var draft = await store.GetCurrentDraftAsync(nodeId);
        using (scope.Use(Fr))
            await store.SaveDraftAsync(draft!, null);

        var restored = await store.RestoreAsync(first.Id);

        Assert.That(restored.Success, Is.True);
        using var check = NewContext();
        var current = await check.Set<ContentVersion>().AsNoTracking()
            .InVariant(Fr).SingleAsync(v => v.NodeId == nodeId && v.IsCurrentDraft);
        Assert.That(current.VersionNumber, Is.EqualTo(2));
    }

    [Test]
    public async Task DeleteVariantAsync_DeletesANonLiveVariant()
    {
        var nodeId = await CreateDefaultPublishedAsync();

        await using var ctx = NewContext();
        var store = TestStore.Create<ContentBlockDTO>(ctx, "contentblocks");
        await store.CreateVariantAsync(nodeId, Fr);

        Assert.That((await store.DeleteVariantAsync(nodeId, Fr)).Success, Is.True);

        // The translation goes to the recycle bin: its version stays, in an entry and no longer the current draft.
        using var check = NewContext();
        var french = await check.Set<ContentVersion>().InVariant(Fr).SingleAsync(v => v.NodeId == nodeId);
        Assert.That((french.RecycleBinEntryId, french.IsCurrentDraft), Is.EqualTo(((Guid?)check.Set<RecycleBinEntryDTO>().Single().Id, false)));
        Assert.That(await check.Set<ContentVersion>().DefaultVariant().CountAsync(v => v.NodeId == nodeId), Is.GreaterThan(0));
    }

    [Test]
    public async Task DeleteVariantAsync_RefusesTheDefaultAndALiveVariantAndAMissingOne()
    {
        var nodeId = await CreateDefaultPublishedAsync();

        await using var ctx = NewContext();
        var scope = new ContentVariantScope();
        var store = TestStore.Create<ContentBlockDTO>(ctx, "contentblocks", variantScope: scope);
        await store.CreateVariantAsync(nodeId, Fr);
        using (scope.Use(Fr))
            await store.PublishAsync(nodeId);

        var defaultResult = await store.DeleteVariantAsync(nodeId, ContentVariant.Default);
        var liveResult = await store.DeleteVariantAsync(nodeId, Fr);
        var missingResult = await store.DeleteVariantAsync(nodeId, new ContentVariant("de", ""));
        Assert.Multiple(() =>
        {
            Assert.That(defaultResult.Success, Is.False);
            Assert.That(defaultResult.ErrorMessage, Is.EqualTo(ContentStore<ContentBlockDTO>.DefaultVariantDeleteMessage));
            Assert.That(liveResult.Success, Is.False);
            Assert.That(liveResult.ErrorMessage, Is.EqualTo(ContentStore<ContentBlockDTO>.LiveVariantDeleteMessage));
            Assert.That(missingResult.Success, Is.False);
            Assert.That(missingResult.ErrorMessage, Is.EqualTo(ContentStore<ContentBlockDTO>.VariantNotFoundMessage));
        });
    }

    [Test]
    public async Task CreateVariantAsync_IsGated_AndReportsTheVariant()
    {
        var nodeId = await CreateDefaultPublishedAsync();

        await using var ctx = NewContext();
        var gate = new RecordingGate(allow: false);
        var store = TestStore.Create<ContentBlockDTO>(ctx, "contentblocks", lifecycle: gate);

        var result = await store.CreateVariantAsync(nodeId, Fr);

        Assert.Multiple(() =>
        {
            Assert.That(result.Success, Is.False);
            Assert.That(result.ErrorMessage, Is.EqualTo("denied"));
            Assert.That(gate.LastOperation?.Action, Is.EqualTo(ContentLifecycleAction.CreateVariant));
            Assert.That(gate.LastOperation?.Variant, Is.EqualTo(Fr));
        });
    }

    [Test]
    public async Task DeleteVariantAsync_IsGated_AndReportsTheVariant()
    {
        var nodeId = await CreateDefaultPublishedAsync();

        await using var ctx = NewContext();
        await TestStore.Create<ContentBlockDTO>(ctx, "contentblocks").CreateVariantAsync(nodeId, Fr);
        var gate = new RecordingGate(allow: false);
        var store = TestStore.Create<ContentBlockDTO>(ctx, "contentblocks", lifecycle: gate);

        var deleted = await store.DeleteVariantAsync(nodeId, Fr);

        Assert.Multiple(() =>
        {
            Assert.That(deleted.Success, Is.False);
            Assert.That(gate.LastOperation?.Action, Is.EqualTo(ContentLifecycleAction.DeleteVariant));
            Assert.That(gate.LastOperation?.Variant, Is.EqualTo(Fr));
        });
    }

    [Test]
    public async Task DeleteVariantAsync_JoinsAnAmbientTransaction()
    {
        var nodeId = await CreateDefaultPublishedAsync();

        await using var ctx = NewContext();
        var store = TestStore.Create<ContentBlockDTO>(ctx, "contentblocks");
        await store.CreateVariantAsync(nodeId, Fr);

        await using var transaction = await ctx.Database.BeginTransactionAsync();
        Assert.That((await store.DeleteVariantAsync(nodeId, Fr)).Success, Is.True);
        await transaction.CommitAsync();
    }

    [Test]
    public async Task DeleteVariantAsync_FailedDelete_KeepsTheVariantAndItsPageHistory()
    {
        var nodeId = await CreateDefaultPublishedAsync();

        await using var seed = NewContext();
        await TestStore.Create<ContentBlockDTO>(seed, "contentblocks").CreateVariantAsync(nodeId, Fr);
        var frVersion = await seed.Set<ContentVersion>().AsNoTracking()
            .InVariant(Fr).SingleAsync(v => v.NodeId == nodeId && v.IsCurrentDraft);

        await using (var history = NewContext())
        {
            history.Add(new PageSetSnapshot
            {
                Id = Guid.NewGuid(),
                PageNodeId = nodeId,
                PageVersionId = frVersion.Id,
                Culture = "fr",
                Kind = PageSetSnapshotKind.Draft,
                StateHash = "x",
                CreatedUtc = DateTime.UtcNow,
            });
            await history.SaveChangesAsync();
        }

        await using var ctx = NewContext();
        var failing = new ThrowingSaveStore<ContentBlockDTO>(ctx);

        Assert.That((await failing.DeleteVariantAsync(nodeId, Fr)).Success, Is.False);

        using var check = NewContext();
        Assert.Multiple(() =>
        {
            Assert.That(check.Set<PageSetSnapshot>().Count(s => s.PageNodeId == nodeId), Is.EqualTo(1));
            Assert.That(check.Set<ContentVersion>().Any(v => v.Id == frVersion.Id), Is.True);
        });
    }

    [Test]
    public async Task CreateAndDeleteVariant_ReportTheirOwnVariant_NotTheAmbientScope()
    {
        var nodeId = await CreateDefaultPublishedAsync();

        await using var ctx = NewContext();
        var recorder = Substitute.For<IContentChangeRecorder>();
        var scope = new ContentVariantScope();
        var store = TestStore.Create<ContentBlockDTO>(ctx, "contentblocks", variantScope: scope, recorder: recorder);

        using (scope.Use(new ContentVariant("de", string.Empty)))
        {
            await store.CreateVariantAsync(nodeId, Fr);
            await store.DeleteVariantAsync(nodeId, Fr);
        }

        await recorder.Received(1).RecordAsync(
            Arg.Is<ContentChange>(c => c.Kind == ContentChangeKind.Created && c.Variant == Fr), Arg.Any<CancellationToken>());
        await recorder.Received(1).RecordAsync(
            Arg.Is<ContentChange>(c => c.Kind == ContentChangeKind.Deleted && c.Variant == Fr), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task RestoreAsync_ReportsTheHistoricalVersionsVariant_NotTheAmbientScope()
    {
        var nodeId = await CreateDefaultPublishedAsync();

        await using (var seed = NewContext())
        {
            var scope = new ContentVariantScope();
            var store = TestStore.Create<ContentBlockDTO>(seed, "contentblocks", variantScope: scope);
            using (scope.Use(Fr))
            {
                await store.CreateVariantAsync(nodeId, Fr);
                var draft = await store.GetCurrentDraftAsync(nodeId);
                draft!.Version.Title = "fr edit";
                await store.SaveDraftAsync(draft, null);
            }
        }

        Guid frZero;
        await using (var read = NewContext())
        {
            var zero = await read.Set<ContentVersion>().AsNoTracking()
                .InVariant(Fr).SingleAsync(v => v.NodeId == nodeId && v.VersionNumber == 0);
            frZero = zero.Id;
        }

        await using var ctx = NewContext();
        var recorder = Substitute.For<IContentChangeRecorder>();
        var restoreScope = new ContentVariantScope();
        var restoreStore = TestStore.Create<ContentBlockDTO>(ctx, "contentblocks", variantScope: restoreScope, recorder: recorder);

        using (restoreScope.Use(new ContentVariant("de", string.Empty)))
            Assert.That((await restoreStore.RestoreAsync(frZero)).Success, Is.True);

        await recorder.Received(1).RecordAsync(
            Arg.Is<ContentChange>(c => c.Kind == ContentChangeKind.Restored && c.Variant == Fr), Arg.Any<CancellationToken>());
    }


    [Test]
    public async Task DeleteAsync_DeletingANode_DeletesEveryVariant()
    {
        var nodeId = await CreateDefaultPublishedAsync();

        await using (var ctx = NewContext())
        {
            var scope = new ContentVariantScope();
            var store = TestStore.Create<ContentBlockDTO>(ctx, "contentblocks", variantScope: scope);
            await store.CreateVariantAsync(nodeId, Fr);

            Assert.That(await store.DeleteAsync(nodeId, softDelete: false), Is.True);
        }

        using var check = NewContext();
        Assert.Multiple(async () =>
        {
            Assert.That(await check.Set<ContentVersion>().AsNoTracking().AnyAsync(v => v.NodeId == nodeId), Is.False);
            Assert.That(await check.Set<ContentBlockDTO>().AsNoTracking().AnyAsync(b => b.Version.NodeId == nodeId), Is.False);
        });
    }

    private sealed class RecordingGate(bool allow) : IContentLifecycle
    {
        public ContentOperation? LastOperation { get; private set; }

        public Task<ContentGuardDecision> AuthorizeAsync(ContentOperation operation, CancellationToken ct = default)
            => Task.FromResult(ContentGuardDecision.Allow);

        public Task<T> RunAsync<T>(
            ContentOperation operation, Func<CancellationToken, Task<T>> work, Func<string, T> denied, CancellationToken ct = default)
        {
            LastOperation = operation;
            return allow ? work(ct) : Task.FromResult(denied("denied"));
        }

        public Task<T> RunAsSystemAsync<T>(
            ContentOperation operation, Func<CancellationToken, Task<T>> work, Func<string, T> denied, CancellationToken ct = default)
            => RunAsync(operation, work, denied, ct);
    }

    private sealed class ThrowingSaveStore<T>(CmsDbContext ctx) : ContentStore<T>(ctx,
        new TestReadContext(ContentReadMode.Published),
        new ChangeSetScope(ctx, new DefaultContentUserContext()),
        new DefaultContentUserContext(),
        "contentblocks") where T : class, IVersionedContent
    {
        protected override Task<int> SaveChangesAsync(CancellationToken ct)
            => throw new DbUpdateException("conflict", (Exception?)null);
    }
}
