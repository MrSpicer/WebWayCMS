using Microsoft.EntityFrameworkCore;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;

namespace WebWayCMS.Data.Tests;

/// <summary>
/// Route rows and media reference checks under the site filter: a route row takes its owner's site, and the global
/// uniqueness checks (route patterns, blob references) look past the current site.
/// </summary>
[TestFixture]
public class SiteScopedWriteTests
{
    private static readonly Guid SiteA = Guid.Parse("a0000000-0000-4000-8000-000000000001");
    private static readonly Guid SiteB = Guid.Parse("b0000000-0000-4000-8000-000000000002");

    private string _db = null!;

    [SetUp]
    public void SetUp() => _db = TestContexts.NewDb();

    private CMSRouteService Routes(CmsDbContext ctx) => new(ctx, Substitute.For<ICMSRouteRegistry>());

    private async Task<Guid> NodeInAsync(Guid siteId)
    {
        await using var ctx = TestContexts.Cms(_db);
        var node = new ContentNode { Id = Guid.NewGuid(), ContentTypeKey = "pages", SiteId = siteId };
        ctx.Set<ContentNode>().Add(node);
        await ctx.SaveChangesAsync();
        return node.Id;
    }

    private async Task<CMSRouteDTO> StoredRouteAsync(string pattern)
    {
        await using var ctx = TestContexts.Cms(_db);
        return await ctx.Set<CMSRouteDTO>().SingleAsync(r => r.Pattern == pattern);
    }

    [Test]
    public async Task Upsert_OwnedRow_TakesTheOwnersSite()
    {
        var owner = await NodeInAsync(SiteB);

        await using var ctx = SiteContexts.Cms(_db, SiteA);
        var result = await Routes(ctx).UpsertAsync(new CMSRouteDTO { Pattern = "/owned", OwningContentNodeId = owner });

        Assert.That(result.Success, Is.True, result.ErrorMessage);
        Assert.That((await StoredRouteAsync("/owned")).SiteId, Is.EqualTo(SiteB));
    }

    [Test]
    public async Task Upsert_OwnerNotFound_TakesTheCurrentSite()
    {
        await using var ctx = SiteContexts.Cms(_db, SiteA);
        var result = await Routes(ctx).UpsertAsync(new CMSRouteDTO { Pattern = "/orphan", OwningContentNodeId = Guid.NewGuid() });

        Assert.That(result.Success, Is.True, result.ErrorMessage);
        Assert.That((await StoredRouteAsync("/orphan")).SiteId, Is.EqualTo(SiteA));
    }

    [Test]
    public async Task Upsert_UnownedRow_TakesTheCurrentSite()
    {
        await using var ctx = SiteContexts.Cms(_db, SiteA);
        var result = await Routes(ctx).UpsertAsync(new CMSRouteDTO { Pattern = "/manual" });

        Assert.That(result.Success, Is.True, result.ErrorMessage);
        Assert.That((await StoredRouteAsync("/manual")).SiteId, Is.EqualTo(SiteA));
    }

    [Test]
    public async Task Upsert_PatternHeldInAnotherSite_IsACollision()
    {
        var otherOwner = await NodeInAsync(SiteB);
        await using (var b = SiteContexts.Cms(_db, SiteB))
            Assert.That((await Routes(b).UpsertAsync(new CMSRouteDTO { Pattern = "/shared", OwningContentNodeId = otherOwner })).Success, Is.True);

        var owner = await NodeInAsync(SiteA);
        await using var a = SiteContexts.Cms(_db, SiteA);
        var result = await Routes(a).UpsertAsync(new CMSRouteDTO { Pattern = "/shared", OwningContentNodeId = owner });

        Assert.That(result.Success, Is.False);
    }

    [Test]
    public async Task Upsert_RouteItemOwnedInAnotherSite_IsRefused()
    {
        var routeNode = Guid.NewGuid();
        var otherOwner = await NodeInAsync(SiteB);
        await using (var b = SiteContexts.Cms(_db, SiteB))
            Assert.That((await Routes(b).UpsertAsync(new CMSRouteDTO { Pattern = "/x", OwningContentNodeId = otherOwner, RouteNodeId = routeNode })).Success, Is.True);

        var owner = await NodeInAsync(SiteA);
        await using var a = SiteContexts.Cms(_db, SiteA);
        var result = await Routes(a).UpsertAsync(new CMSRouteDTO { Pattern = "/y", OwningContentNodeId = owner, RouteNodeId = routeNode });

        Assert.That(result.ErrorMessage, Is.EqualTo("This route belongs to another content item."));
    }

    [Test]
    public async Task MediaDelete_BlobUsedByAnImageInAnotherSite_IsRefused()
    {
        await using var a = SiteContexts.Cms(_db, SiteA);
        var library = new MediaLibrary(a, new MediaBlobStore(a), new CmsTransaction(a));
        var added = await library.AddAsync([0x89, 0x50, 0x4E, 0x47], "image/png", "a.png", 1, 1);

        await using (var b = TestContexts.Cms(_db))
        {
            b.Set<ImageDTO>().Add(new ImageDTO
            {
                VersionId = Guid.NewGuid(),
                BlobHash = added.Blob!.Hash,
                AltText = "alt",
                Version = new ContentVersion { Node = new ContentNode { Id = Guid.NewGuid(), SiteId = SiteB } }
            });
            await b.SaveChangesAsync();
        }

        var result = await library.DeleteAsync(added.Blob!.Hash);

        Assert.That(result.ErrorMessage, Is.EqualTo(MediaLibrary.ReferencedMessage));
    }
}
