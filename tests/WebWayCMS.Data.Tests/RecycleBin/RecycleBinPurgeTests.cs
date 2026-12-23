using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.ContentTypes;
using WebWayCMS.Data.Services.Hooks;
using WebWayCMS.Data.Services.RecycleBin;
using WebWayCMS.Data.Services.Variants;

namespace WebWayCMS.Data.Tests.RecycleBin;

/// <summary>Deleting a recycle bin translation entry for good, and the bin store's purge helpers.</summary>
[TestFixture]
public class RecycleBinPurgeTests
{
    private const string Type = "contentblocks";
    private static readonly ContentVariant Fr = new("fr", string.Empty);

    private string _db = null!;
    private IContentTypeRegistry _types = null!;
    private IContentVersionDeletionHook _hook = null!;

    [SetUp]
    public void SetUp()
    {
        _db = TestContexts.NewDb();
        _types = Substitute.For<IContentTypeRegistry>();
        _types.Get(Type).Returns(new ContentTypeDescriptor(Type, typeof(ContentBlockDTO)));
        _hook = Substitute.For<IContentVersionDeletionHook>();
    }

    private CmsDbContext NewContext() => TestContexts.Cms(_db);

    private ContentStore<ContentBlockDTO> Store(CmsDbContext ctx)
        => TestStore.Create<ContentBlockDTO>(ctx, Type, hooks: new ContentStoreHooks([], [_hook]));

    private RecycleBinStore Bin(CmsDbContext ctx, IContentStore<ContentBlockDTO>? store = null)
    {
        var services = new ServiceCollection().AddSingleton(store ?? Store(ctx)).BuildServiceProvider();
        return new RecycleBinStore(ctx, Substitute.For<ICMSRouteService>(), new ChangeSetScope(ctx, new DefaultContentUserContext()), _types, services);
    }

    /// <summary>An item with a French translation in the bin; the entry.</summary>
    private async Task<(Guid Node, RecycleBinEntryDTO Entry)> BinnedTranslationAsync()
    {
        await using var ctx = NewContext();
        var store = Store(ctx);
        var dto = new ContentBlockDTO { Content = "c", Version = new ContentVersion { Title = "About", Node = new ContentNode() } };
        await store.SaveDraftAsync(dto, null);
        await store.CreateVariantAsync(dto.Version.NodeId, Fr);
        await store.DeleteVariantAsync(dto.Version.NodeId, Fr);
        return (dto.Version.NodeId, await ctx.Set<RecycleBinEntryDTO>().AsNoTracking().Include(e => e.Members).SingleAsync());
    }

    [Test]
    public async Task PurgeVariantAsync_DeletesTheTranslationsVersionsForGood_ThenTheEntry()
    {
        var (node, entry) = await BinnedTranslationAsync();

        (bool, string?) result;
        await using (var ctx = NewContext())
            result = await Bin(ctx).PurgeVariantAsync(entry);

        await using var check = NewContext();
        Assert.Multiple(async () =>
        {
            Assert.That(result, Is.EqualTo((true, (string?)null)));
            Assert.That(await check.Set<ContentVersion>().InVariant(Fr).AnyAsync(v => v.NodeId == node), Is.False);
            Assert.That(await check.Set<ContentVersion>().AnyAsync(v => v.NodeId == node), Is.True, "the default stays");
            Assert.That(await check.Set<RecycleBinEntryDTO>().AnyAsync(), Is.False);
            await _hook.Received(1).DeletingAsync(Arg.Is<IReadOnlyCollection<Guid>>(ids => ids.Count == 1), Arg.Any<CancellationToken>());
        });
    }

    [Test]
    public async Task PurgeVariantAsync_NotInstalled_OrTheStoreFails_KeepsTheEntry()
    {
        var (_, entry) = await BinnedTranslationAsync();
        var failing = Substitute.For<IContentStore<ContentBlockDTO>, IRecycleBinWriter>();
        ((IRecycleBinWriter)failing).PurgeVersionsAsync(entry.Id, Arg.Any<CancellationToken>()).Returns(false);

        await using var ctx = NewContext();
        var failed = await Bin(ctx, failing).PurgeVariantAsync(entry);
        _types.Get(Type).Returns((ContentTypeDescriptor?)null);
        var notInstalled = await Bin(ctx).PurgeVariantAsync(entry);

        Assert.Multiple(async () =>
        {
            Assert.That(failed, Is.EqualTo((false, (string?)RecycleBinStore.PurgeFailedMessage)));
            Assert.That(notInstalled, Is.EqualTo((false, (string?)RecycleBinStore.NotInstalledMessage(Type))));
            Assert.That(await ctx.Set<RecycleBinEntryDTO>().CountAsync(), Is.EqualTo(1));
        });
    }

    [Test]
    public async Task PurgeVersionsAsync_NothingTagged_IsDone_AndAFailedSave_IsFalse()
    {
        var (_, entry) = await BinnedTranslationAsync();

        await using var ctx = NewContext();
        Assert.Multiple(async () =>
        {
            Assert.That(await Store(ctx).PurgeVersionsAsync(Guid.NewGuid()), Is.True);
            Assert.That(await new ThrowingSaveStore(ctx).PurgeVersionsAsync(entry.Id), Is.False);
        });
    }

    [Test]
    public async Task RestoreAsync_AVersionOfABinnedTranslation_IsNotFound()
    {
        var (node, entry) = await BinnedTranslationAsync();

        await using var ctx = NewContext();
        var tagged = await ctx.Set<ContentVersion>().Where(v => v.RecycleBinEntryId == entry.Id).Select(v => v.Id).FirstAsync();
        var result = await Store(ctx).RestoreAsync(tagged);

        Assert.Multiple(async () =>
        {
            Assert.That(result.Success, Is.False);
            Assert.That(result.ErrorMessage, Is.EqualTo("Version not found."));
            Assert.That(await ctx.Set<ContentVersion>().CountAsync(v => v.NodeId == node && v.RecycleBinEntryId == null && v.Culture == "fr"), Is.Zero);
        });
    }

    [Test]
    public async Task GetMemberTypesAsync_AndRemoveAsync()
    {
        await using var ctx = NewContext();
        var node = new ContentNode { Id = Guid.NewGuid(), ContentTypeKey = "pages" };
        ctx.Set<ContentNode>().Add(node);
        var entry = new RecycleBinEntryDTO { Id = Guid.NewGuid(), NodeId = node.Id, Title = "t", ContentTypeKey = "pages" };
        entry.Members.Add(new RecycleBinEntryNodeDTO { EntryId = entry.Id, NodeId = node.Id });
        ctx.Set<RecycleBinEntryDTO>().Add(entry);
        await ctx.SaveChangesAsync();
        var bin = Bin(ctx);
        entry.Members.Add(new RecycleBinEntryNodeDTO { EntryId = entry.Id, NodeId = Guid.NewGuid() });

        var types = await bin.GetMemberTypesAsync(entry);
        await bin.RemoveAsync(entry);
        await bin.RemoveAsync(entry);

        Assert.Multiple(async () =>
        {
            Assert.That(types, Is.EqualTo(new Dictionary<Guid, string> { [node.Id] = "pages" }));
            Assert.That(await ctx.Set<RecycleBinEntryDTO>().AnyAsync(), Is.False);
            Assert.That(() => bin.GetMemberTypesAsync(null!), Throws.ArgumentNullException);
            Assert.That(() => bin.PurgeVariantAsync(null!), Throws.ArgumentNullException);
            Assert.That(() => bin.RemoveAsync(null!), Throws.ArgumentNullException);
            Assert.That(() => Store(ctx).WriteRestoredDraftAsync(null!), Throws.ArgumentNullException);
        });
    }

    private sealed class ThrowingSaveStore(CmsDbContext ctx) : ContentStore<ContentBlockDTO>(ctx,
        new TestReadContext(ContentReadMode.Published),
        new ChangeSetScope(ctx, new DefaultContentUserContext()),
        new DefaultContentUserContext(),
        Type)
    {
        protected override Task<int> SaveChangesAsync(CancellationToken ct)
            => throw new DbUpdateException("conflict", (Exception?)null);
    }
}
