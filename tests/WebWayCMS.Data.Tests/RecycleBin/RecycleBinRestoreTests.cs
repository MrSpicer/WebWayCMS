using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.ContentTypes;
using WebWayCMS.Data.Services.RecycleBin;
using WebWayCMS.Data.Services.Scheduling;
using WebWayCMS.Data.Services.Variants;

namespace WebWayCMS.Data.Tests.RecycleBin;

/// <summary><see cref="RecycleBinStore.RestoreAsync"/>: an entry comes back whole, as unpublished drafts.</summary>
[TestFixture]
public class RecycleBinRestoreTests
{
    private const string Type = "contentblocks";
    private static readonly ContentVariant Fr = new("fr", string.Empty);

    private string _db = null!;
    private IContentTypeRegistry _types = null!;

    [SetUp]
    public void SetUp()
    {
        _db = TestContexts.NewDb();
        _types = Substitute.For<IContentTypeRegistry>();
        _types.Get(Type).Returns(new ContentTypeDescriptor(Type, typeof(ContentBlockDTO)));
    }

    private CmsDbContext NewContext() => TestContexts.Cms(_db);

    private static ContentStore<ContentBlockDTO> Store(CmsDbContext ctx) => TestStore.Create<ContentBlockDTO>(ctx, Type);

    private RecycleBinStore Bin(CmsDbContext ctx)
    {
        var services = new ServiceCollection().AddSingleton<IContentStore<ContentBlockDTO>>(Store(ctx)).BuildServiceProvider();
        return new RecycleBinStore(ctx, Substitute.For<ICMSRouteService>(), new ChangeSetScope(ctx, new DefaultContentUserContext()), _types, services);
    }

    private async Task<Guid> CreateAsync(string title, bool publish = true, Guid? parent = null, DateTime? publishStart = null)
    {
        await using var ctx = NewContext();
        var store = Store(ctx);
        var dto = new ContentBlockDTO
        {
            Content = "c",
            Version = new ContentVersion { Title = title, Node = new ContentNode(), PublishStartUtc = publishStart },
        };
        await store.SaveDraftAsync(dto, null);
        var nodeId = dto.Version.NodeId;
        if (publish)
            await store.PublishAsync(nodeId);
        if (parent is { } parentId)
        {
            foreach (var version in await ctx.Set<ContentVersion>().Where(v => v.NodeId == nodeId).ToListAsync())
                ctx.Set<ContentRelation>().Add(new ContentRelation
                {
                    Id = Guid.NewGuid(), SourceVersionId = version.Id, TargetNodeId = parentId, Kind = RelationKind.Containment, Name = "Parent",
                });
            await ctx.SaveChangesAsync();
        }
        return nodeId;
    }

    private async Task<Guid> MoveAsync(params Guid[] nodes)
    {
        await using var ctx = NewContext();
        return (await Bin(ctx).MoveAsync(nodes.Select((n, i) => new RecycleBinMember(n, i)).ToList()))!.Id;
    }

    private async Task<RecycleBinRestoreResult> RestoreAsync(Guid entryId, RestoredParent? parent = null)
    {
        await using var ctx = NewContext();
        return await Bin(ctx).RestoreAsync(entryId, parent);
    }

    private async Task<List<ContentVersion>> VersionsAsync(Guid nodeId)
    {
        await using var ctx = NewContext();
        return await ctx.Set<ContentVersion>().AsNoTracking().Where(v => v.NodeId == nodeId).OrderBy(v => v.VersionNumber).ToListAsync();
    }

    [Test]
    public async Task RestoreAsync_BringsEveryMemberBack_AsAnUnpublishedDraft()
    {
        var item = await CreateAsync("About");
        var child = await CreateAsync("Child", publish: false, parent: item);
        var entry = await MoveAsync(item, child);

        var result = await RestoreAsync(entry);

        var versions = await VersionsAsync(item);
        await using var check = NewContext();
        Assert.Multiple(async () =>
        {
            Assert.That(result, Is.EqualTo(new RecycleBinRestoreResult(true, NodeId: item)));
            Assert.That(await check.Set<ContentNode>().CountAsync(n => n.IsDeleted), Is.Zero);
            Assert.That(await check.Set<RecycleBinEntryDTO>().AnyAsync(), Is.False);
            Assert.That(versions.Select(v => v.State), Is.EqualTo(new[] { ContentVersionState.Archived, ContentVersionState.Draft }));
            Assert.That(versions.Select(v => v.IsCurrentDraft), Is.EqualTo(new[] { false, true }));
            Assert.That(versions[1].ChangeNote, Is.EqualTo(ContentStore<ContentBlockDTO>.RestoredFromBinNote));
            var childDraft = (await VersionsAsync(child)).Single(v => v.IsCurrentDraft);
            Assert.That(await check.Set<ContentRelation>().AnyAsync(r => r.SourceVersionId == childDraft.Id && r.TargetNodeId == item), Is.True);
        });
    }

    [Test]
    public async Task RestoreAsync_APublishDateThatPassedInTheBin_IsNotDue()
    {
        var item = await CreateAsync("Later", publish: false, publishStart: DateTime.UtcNow.AddMilliseconds(200));
        var entry = await MoveAsync(item);
        await Task.Delay(300);

        await RestoreAsync(entry);

        await using var check = NewContext();
        var draft = await check.Set<ContentVersion>().SingleAsync(v => v.NodeId == item && v.IsCurrentDraft);
        Assert.Multiple(async () =>
        {
            Assert.That(draft.PublishStartUtc, Is.Not.Null, "the date is kept");
            Assert.That(await check.Set<ContentVersion>().DueStarts(DateTime.UtcNow).AnyAsync(v => v.NodeId == item), Is.False);
        });
    }

    [Test]
    public async Task RestoreAsync_ParentInTheBin_IsRefused()
    {
        var parent = await CreateAsync("Parent");
        var child = await CreateAsync("Child", parent: parent);
        var childEntry = await MoveAsync(child);
        await MoveAsync(parent);

        var result = await RestoreAsync(childEntry);

        Assert.That(result, Is.EqualTo(new RecycleBinRestoreResult(false, RecycleBinStore.ParentInBinMessage("Parent"))));
    }

    [Test]
    public async Task RestoreAsync_ParentGone_NeedsANewParent_ThenMovesUnderIt_OrToTheTop()
    {
        var parent = await CreateAsync("Parent");
        var other = await CreateAsync("Other");
        var child = await CreateAsync("Child", parent: parent);
        var second = await CreateAsync("Second", parent: parent);
        await using (var ctx = NewContext())
        {
            // A plain reference keeps its target.
            var draft = await ctx.Set<ContentVersion>().SingleAsync(v => v.NodeId == child && v.IsCurrentDraft);
            ctx.Set<ContentRelation>().Add(new ContentRelation
            {
                Id = Guid.NewGuid(), SourceVersionId = draft.Id, TargetNodeId = other, Kind = RelationKind.Reference, Name = "Related",
            });
            await ctx.SaveChangesAsync();
        }
        var childEntry = await MoveAsync(child);
        var secondEntry = await MoveAsync(second);
        await using (var ctx = NewContext())
        {
            ctx.Set<ContentNode>().Remove(await ctx.Set<ContentNode>().SingleAsync(n => n.Id == parent));
            await ctx.SaveChangesAsync();
        }

        var refused = await RestoreAsync(childEntry);
        var moved = await RestoreAsync(childEntry, new RestoredParent(other));
        var top = await RestoreAsync(secondEntry, new RestoredParent(null));

        await using var check = NewContext();
        var childDraft = await check.Set<ContentVersion>().Include(v => v.Relations).SingleAsync(v => v.NodeId == child && v.IsCurrentDraft);
        var secondDraft = await check.Set<ContentVersion>().Include(v => v.Relations).SingleAsync(v => v.NodeId == second && v.IsCurrentDraft);
        Assert.Multiple(() =>
        {
            Assert.That(refused, Is.EqualTo(new RecycleBinRestoreResult(false, RecycleBinStore.ParentGoneMessage, NeedsParent: true)));
            Assert.That((moved.Success, top.Success), Is.EqualTo((true, true)));
            Assert.That(childDraft.Relations.Select(r => (r.Kind, r.TargetNodeId)),
                Is.EquivalentTo(new[] { (RelationKind.Containment, other), (RelationKind.Reference, other) }));
            Assert.That(secondDraft.Relations, Is.Empty);
        });
    }

    [Test]
    public async Task RestoreAsync_TakenSlug_GetsTheFirstFreeSuffix()
    {
        var item = await CreateAsync("About");
        var entry = await MoveAsync(item);
        await CreateAsync("About");
        await CreateAsync("About 2");
        await using (var ctx = NewContext())
        {
            // "About 2" normalises to about-2: the restored one takes about-3.
            Assert.That(await ctx.Set<ContentVersion>().AnyAsync(v => v.Slug == "about-2"), Is.True);
        }

        var result = await RestoreAsync(entry);

        var draft = (await VersionsAsync(item)).Single(v => v.IsCurrentDraft);
        Assert.Multiple(() =>
        {
            Assert.That(result.Notice, Is.EqualTo(RecycleBinStore.SlugTakenNotice("about", "about-3")));
            Assert.That(draft.Slug, Is.EqualTo("about-3"));
        });
    }

    [Test]
    public async Task RestoreAsync_Translation_ComesBack_UnlessStartedAgain_OrItsItemIsInTheBin()
    {
        var item = await CreateAsync("About");
        await using (var ctx = NewContext())
        {
            await Store(ctx).CreateVariantAsync(item, Fr);
            await Store(ctx).DeleteVariantAsync(item, Fr);
        }
        Guid entry;
        await using (var ctx = NewContext())
            entry = (await ctx.Set<RecycleBinEntryDTO>().SingleAsync()).Id;

        await using (var ctx = NewContext())
            await Store(ctx).CreateVariantAsync(item, Fr);
        var recreated = await RestoreAsync(entry);
        await using (var ctx = NewContext())
        {
            var fresh = await ctx.Set<ContentVersion>().InVariant(Fr).SingleAsync(v => v.NodeId == item && v.IsCurrentDraft);
            ctx.Remove(fresh);
            await ctx.SaveChangesAsync();
        }
        var itemEntry = await MoveAsync(item);
        var itemBinned = await RestoreAsync(entry);
        await RestoreAsync(itemEntry);

        var restored = await RestoreAsync(entry);

        var french = (await VersionsAsync(item)).Where(v => v.Culture == "fr").ToList();
        Assert.Multiple(() =>
        {
            Assert.That(recreated.ErrorMessage, Is.EqualTo(RecycleBinStore.RecreatedVariantMessage));
            Assert.That(itemBinned.ErrorMessage, Is.EqualTo(RecycleBinStore.ItemInBinMessage("About")));
            Assert.That(restored, Is.EqualTo(new RecycleBinRestoreResult(true, NodeId: item)));
            Assert.That(french.All(v => v.RecycleBinEntryId == null), Is.True);
            Assert.That(french.Count(v => v.IsCurrentDraft), Is.EqualTo(1));
        });
    }

    [Test]
    public async Task RestoreAsync_NotInTheBin_OrNotInstalled_IsRefused()
    {
        var item = await CreateAsync("About");
        var entry = await MoveAsync(item);
        _types.Get(Type).Returns((ContentTypeDescriptor?)null);

        Assert.Multiple(async () =>
        {
            Assert.That((await RestoreAsync(Guid.NewGuid())).ErrorMessage, Is.EqualTo(RecycleBinStore.NotInBinMessage));
            Assert.That((await RestoreAsync(entry)).ErrorMessage, Is.EqualTo(RecycleBinStore.NotInstalledMessage(Type)));
        });
    }
}
