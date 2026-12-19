using Microsoft.EntityFrameworkCore;

using NUnit.Framework;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.ContentTypes;

namespace WebWayCMS.Data.Tests;

[TestFixture]
public class TenantScopedContentTests
{
    private static readonly Guid SiteA = Guid.Parse("a1000000-0000-4000-8000-000000000001");
    private static readonly Guid SiteB = Guid.Parse("b1000000-0000-4000-8000-000000000002");

    private string _db = null!;

    [SetUp]
    public void SetUp() => _db = TestContexts.NewDb();

    private static ContentBlockDTO Block(string title) => new()
    {
        Content = "c",
        Version = new ContentVersion { Title = title }
    };

    private static ContentStore<ContentBlockDTO> Store(CmsDbContext ctx, ContentTypeScope contentTypeScope)
        => TestStore.Create<ContentBlockDTO>(ctx, "contentblocks", scope: contentTypeScope);

    private static CmsDbContext Ctx(string db, Guid? site) => SiteContexts.Cms(db, site);

    [Test]
    public void Descriptor_ScopeDefaultsToSite_AndCanBeTenant()
    {
        Assert.Multiple(() =>
        {
            Assert.That(new ContentTypeDescriptor("blocks", typeof(ContentBlockDTO)).Scope, Is.EqualTo(ContentTypeScope.Site));
            Assert.That(new ContentTypeDescriptor("images", typeof(ContentBlockDTO), scope: ContentTypeScope.Tenant).Scope,
                Is.EqualTo(ContentTypeScope.Tenant));
        });
    }

    [Test]
    public async Task Create_TenantScopedType_StampsNoSite_AndIsVisibleFromEverySite()
    {
        Guid nodeId;
        await using (var ctx = Ctx(_db, SiteA))
        {
            var block = Block("shared");
            var created = await Store(ctx, ContentTypeScope.Tenant).SaveDraftAsync(block, null);
            Assert.That(created.Success, Is.True);
            nodeId = created.NodeId;
        }

        await using var raw = TestContexts.Cms(_db);
        Assert.That((await raw.Set<ContentNode>().SingleAsync(n => n.Id == nodeId)).SiteId, Is.Null);

        await using var fromA = Ctx(_db, SiteA);
        await using var fromB = Ctx(_db, SiteB);
        await using var noSite = Ctx(_db, null);
        Assert.Multiple(async () =>
        {
            Assert.That(await Store(fromA, ContentTypeScope.Tenant).GetCurrentDraftAsync(nodeId), Is.Not.Null);
            Assert.That(await Store(fromB, ContentTypeScope.Tenant).GetCurrentDraftAsync(nodeId), Is.Not.Null);
            Assert.That(await Store(noSite, ContentTypeScope.Tenant).GetCurrentDraftAsync(nodeId), Is.Not.Null);
        });
    }

    [Test]
    public async Task Create_SiteScopedType_StampsTheCurrentSite_AndOtherSitesDoNotSeeIt()
    {
        Guid nodeId;
        await using (var ctx = Ctx(_db, SiteA))
        {
            var block = Block("private");
            nodeId = (await Store(ctx, ContentTypeScope.Site).SaveDraftAsync(block, null)).NodeId;
        }

        await using var raw = TestContexts.Cms(_db);
        Assert.That((await raw.Set<ContentNode>().SingleAsync(n => n.Id == nodeId)).SiteId, Is.EqualTo(SiteA));

        await using var other = Ctx(_db, SiteB);
        Assert.That(await Store(other, ContentTypeScope.Site).GetCurrentDraftAsync(nodeId), Is.Null);
    }

    [Test]
    public void SiteIdForNewRow_TenantScope_IsNull()
    {
        using var ctx = Ctx(_db, SiteA);

        Assert.That(ctx.SiteIdForNewRow(Guid.Empty, ContentTypeScope.Tenant), Is.Null);
        Assert.That(ctx.SiteIdForNewRow(SiteB, ContentTypeScope.Tenant), Is.Null);
    }

    [Test]
    public async Task TenantNode_IsNotReportedAsAnotherSitesContent()
    {
        await using (var ctx = Ctx(_db, SiteA))
        {
            await Store(ctx, ContentTypeScope.Tenant).SaveDraftAsync(Block("shared"), null);
        }

        await using var raw = TestContexts.Cms(_db);
        var tenantNode = await raw.Set<ContentNode>().IgnoreQueryFilters([Data.DbContexts.CmsQueryFilters.Site]).SingleAsync();

        await using var fromA = Ctx(_db, SiteA);
        var relations = new ContentRelations(fromA);
        Assert.That(await relations.AnyInAnotherSiteAsync([tenantNode.Id]), Is.False);
    }

    [Test]
    public async Task TenantScopedContainment_UnderASiteItem_IsRefused()
    {
        Guid zoneId;
        await using (var ctx = Ctx(_db, SiteA))
        {
            var zone = new ContentZoneDTO
            {
                Name = "Main",
                Version = new ContentVersion { Title = "Main" }
            };
            var saved = await TestStore.Create<ContentZoneDTO>(ctx, "contentzones").SaveDraftAsync(zone, null);
            zoneId = saved.NodeId;
        }

        await using var ctxForWrite = Ctx(_db, SiteA);
        var block = Block("shared");
        block.Version.RelationWrites = new Dictionary<string, IReadOnlyList<RelationWrite>>
        {
            [ZoneRelations.Zone] = [new RelationWrite(zoneId, 0, string.Empty, RelationKind.Containment)]
        };
        var result = await Store(ctxForWrite, ContentTypeScope.Tenant).SaveDraftAsync(block, null);

        Assert.That(result.Success, Is.False);
        Assert.That(result.ErrorMessage, Is.EqualTo(ContentStore<ContentBlockDTO>.TenantContainmentMessage));
    }

    [Test]
    public async Task TenantScopedContainment_WithoutTargets_OrUnderATenantItem_IsAllowed()
    {
        Guid tenantZoneId;
        await using (var ctx = Ctx(_db, SiteA))
        {
            var zone = new ContentZoneDTO { Name = "Shared", Version = new ContentVersion { Title = "Shared" } };
            tenantZoneId = (await TestStore.Create<ContentZoneDTO>(ctx, "contentzones", scope: ContentTypeScope.Tenant)
                .SaveDraftAsync(zone, null)).NodeId;
        }

        await using var ctxForWrite = Ctx(_db, SiteA);
        var noRelation = await Store(ctxForWrite, ContentTypeScope.Tenant).SaveDraftAsync(Block("one"), null);
        var block = Block("two");
        block.Version.RelationWrites = new Dictionary<string, IReadOnlyList<RelationWrite>>
        {
            [ZoneRelations.Zone] = [new RelationWrite(tenantZoneId, 0, string.Empty, RelationKind.Containment)]
        };
        var underTenant = await Store(ctxForWrite, ContentTypeScope.Tenant).SaveDraftAsync(block, null);

        Assert.Multiple(() =>
        {
            Assert.That(noRelation.Success, Is.True);
            Assert.That(underTenant.Success, Is.True);
        });
    }
}
