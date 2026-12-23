using Microsoft.EntityFrameworkCore;

using NUnit.Framework;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;

namespace WebWayCMS.Data.Tests;

/// <summary>
/// The <see cref="CmsQueryFilters.Site"/> filter and the site a new row gets: reads through a context with a site context
/// see only that site's nodes, versions, content rows and routes; writes stamp it; a save never changes a node's site.
/// </summary>
[TestFixture]
public class SiteQueryFilterTests
{
    private static readonly Guid SiteA = Guid.Parse("a0000000-0000-4000-8000-000000000001");
    private static readonly Guid SiteB = Guid.Parse("b0000000-0000-4000-8000-000000000002");

    private string _db = null!;

    [SetUp]
    public void SetUp() => _db = TestContexts.NewDb();

    private ContentStore<ContentBlockDTO> Store(CmsDbContext ctx, ContentReadMode mode = ContentReadMode.Published,
        Services.Caching.IContentReadCache? cache = null)
        => TestStore.Create<ContentBlockDTO>(ctx, "contentblocks", mode, cache);

    private static ContentBlockDTO Block(string title, Guid? siteId = null, bool archived = false) => new()
    {
        Content = "c",
        Version = new ContentVersion { Title = title, Node = new ContentNode { SiteId = siteId ?? Guid.Empty, IsArchived = archived } }
    };

    private async Task<Guid> CreateInAsync(Guid siteId, string title)
    {
        await using var ctx = SiteContexts.Cms(_db, siteId);
        var block = Block(title);
        await Store(ctx).SaveDraftAsync(block, null);
        await Store(ctx).PublishAsync(block.Version.NodeId);
        return block.Version.NodeId;
    }

    [Test]
    public void Context_WithoutSiteContext_FilterIsOffAndNewRowsGetNoSite()
    {
        using var ctx = TestContexts.Cms(_db);

        Assert.Multiple(() =>
        {
            Assert.That(ctx.SiteFilterEnabled, Is.False);
            Assert.That(ctx.CurrentSiteId, Is.Null);
            Assert.That(ctx.SiteIdForNewRow(), Is.EqualTo(Guid.Empty));
            Assert.That(ctx.SiteIdForNewRow(SiteB), Is.EqualTo(SiteB));
        });
    }

    [Test]
    public void Context_WithSite_NewRowsGetTheCurrentSiteUnlessOneIsGiven()
    {
        using var ctx = SiteContexts.Cms(_db, SiteA);

        Assert.Multiple(() =>
        {
            Assert.That(ctx.SiteFilterEnabled, Is.True);
            Assert.That(ctx.CurrentSiteId, Is.EqualTo(SiteA));
            Assert.That(ctx.SiteIdForNewRow(), Is.EqualTo(SiteA));
            Assert.That(ctx.SiteIdForNewRow(Guid.Empty), Is.EqualTo(SiteA));
            Assert.That(ctx.SiteIdForNewRow(SiteB), Is.EqualTo(SiteB));
        });
    }

    [Test]
    public void SiteIdForNewRow_SiteContextWithoutASite_Throws()
    {
        using var ctx = SiteContexts.Cms(_db, null);

        Assert.That(() => ctx.SiteIdForNewRow(), Throws.InvalidOperationException.With.Message.EqualTo(CmsDbContext.NoCurrentSiteMessage));
    }

    [Test]
    public async Task Reads_SeeOnlyTheCurrentSite()
    {
        var a = await CreateInAsync(SiteA, "A");
        var b = await CreateInAsync(SiteB, "B");

        await using var ctx = SiteContexts.Cms(_db, SiteA);
        Assert.Multiple(async () =>
        {
            Assert.That(await ctx.Set<ContentNode>().Select(n => n.Id).ToListAsync(), Is.EqualTo(new[] { a }));
            Assert.That(await ctx.Set<ContentVersion>().Select(v => v.NodeId).Distinct().ToListAsync(), Is.EqualTo(new[] { a }));
            Assert.That(await ctx.Set<ContentBlockDTO>().Select(e => e.Version.NodeId).Distinct().ToListAsync(), Is.EqualTo(new[] { a }));
            Assert.That((await Store(ctx).GetAllAsync()).Select(e => e.Version.NodeId), Is.EqualTo(new[] { a }));
            Assert.That(await Store(ctx).GetAsync(b), Is.Null);
            Assert.That(await Store(ctx).GetCurrentDraftAsync(b), Is.Null);
        });
    }

    [Test]
    public async Task Reads_IgnoringTheFilter_OrWithoutASiteContext_SeeEverySite()
    {
        await CreateInAsync(SiteA, "A");
        await CreateInAsync(SiteB, "B");

        await using var filtered = SiteContexts.Cms(_db, SiteA);
        await using var unfiltered = TestContexts.Cms(_db);
        Assert.Multiple(async () =>
        {
            Assert.That(await filtered.Set<ContentNode>().IgnoreQueryFilters([CmsQueryFilters.Site]).CountAsync(), Is.EqualTo(2));
            Assert.That(await unfiltered.Set<ContentNode>().CountAsync(), Is.EqualTo(2));
            Assert.That(await unfiltered.Set<ContentBlockDTO>().Select(e => e.Version.NodeId).Distinct().CountAsync(), Is.EqualTo(2));
        });
    }

    [Test]
    public async Task Reads_SiteContextWithoutASite_SeeNothing()
    {
        await CreateInAsync(SiteA, "A");

        await using var ctx = SiteContexts.Cms(_db, null);

        Assert.That(await ctx.Set<ContentNode>().CountAsync(), Is.Zero);
    }

    [Test]
    public async Task Routes_AreFilteredBySite()
    {
        await using (var seed = TestContexts.Cms(_db))
        {
            seed.Set<CMSRouteDTO>().AddRange(
                new CMSRouteDTO { Id = Guid.NewGuid(), Pattern = "/a", SiteId = SiteA },
                new CMSRouteDTO { Id = Guid.NewGuid(), Pattern = "/b", SiteId = SiteB });
            await seed.SaveChangesAsync();
        }

        await using var ctx = SiteContexts.Cms(_db, SiteB);

        Assert.That(await ctx.Set<CMSRouteDTO>().Select(r => r.Pattern).ToListAsync(), Is.EqualTo(new[] { "/b" }));
    }

    [Test]
    public async Task RecycleBinEntries_AreFilteredBySite_TenantWideOnesShowInEvery()
    {
        await using (var seed = TestContexts.Cms(_db))
        {
            seed.Set<RecycleBinEntryDTO>().AddRange(
                new RecycleBinEntryDTO { Id = Guid.NewGuid(), SiteId = SiteA, Title = "a" },
                new RecycleBinEntryDTO { Id = Guid.NewGuid(), SiteId = SiteB, Title = "b" },
                new RecycleBinEntryDTO { Id = Guid.NewGuid(), SiteId = null, Title = "tenant" });
            await seed.SaveChangesAsync();
        }

        await using var ctx = SiteContexts.Cms(_db, SiteB);

        Assert.That(await ctx.Set<RecycleBinEntryDTO>().OrderBy(e => e.Title).Select(e => e.Title).ToListAsync(),
            Is.EqualTo(new[] { "b", "tenant" }));
    }

    [Test]
    public async Task Create_StampsTheCurrentSite()
    {
        var node = await CreateInAsync(SiteB, "B");

        await using var ctx = TestContexts.Cms(_db);

        Assert.That((await ctx.Set<ContentNode>().SingleAsync(n => n.Id == node)).SiteId, Is.EqualTo(SiteB));
    }

    [Test]
    public async Task Create_SiteContextWithoutASite_Throws()
    {
        await using var ctx = SiteContexts.Cms(_db, null);

        Assert.That(async () => await Store(ctx).SaveDraftAsync(Block("X"), null),
            Throws.InvalidOperationException.With.Message.EqualTo(CmsDbContext.NoCurrentSiteMessage));
    }

    [Test]
    public async Task Edit_NeverChangesTheNodesSiteOrArchivedFlag()
    {
        var node = await CreateInAsync(SiteA, "A");

        await using (var ctx = SiteContexts.Cms(_db, SiteA))
        {
            var edit = Block("A2", SiteB, archived: true);
            edit.Version.Node.Id = node;
            var result = await Store(ctx).SaveDraftAsync(edit, null);
            Assert.That(result.Success, Is.True, result.ErrorMessage);
        }

        await using var check = TestContexts.Cms(_db);
        var saved = await check.Set<ContentNode>().SingleAsync(n => n.Id == node);
        Assert.Multiple(() =>
        {
            Assert.That(saved.SiteId, Is.EqualTo(SiteA));
            Assert.That(saved.IsArchived, Is.False);
        });
    }

    [Test]
    public async Task CreateWithNodeId_NodeInAnotherSite_IsRefused()
    {
        var node = await CreateInAsync(SiteB, "B");

        await using var ctx = SiteContexts.Cms(_db, SiteA);
        var result = await Store(ctx).CreateWithNodeIdAsync(Block("again"), node);

        Assert.That(result.ErrorMessage, Is.EqualTo(ContentStore<ContentBlockDTO>.AlreadyExistsMessage));
    }

    [Test]
    public async Task PublishedReadCacheKey_IncludesTheSite()
    {
        var node = await CreateInAsync(SiteA, "A");
        var cache = new FakeContentReadCache();

        await using var ctx = SiteContexts.Cms(_db, SiteA);
        await Store(ctx, cache: cache).GetAsync(node);

        Assert.That(cache.Keys.Single(), Does.EndWith(":" + SiteA));
    }
}
