using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Data.Services.Tenancy;

namespace WebWayCMS.Data.Tests;

/// <summary>Sites of tenants that have databases of their own, changed from a request of any tenant.</summary>
[TestFixture]
public class SiteServiceTenantTests
{
    private static readonly Guid Tenant = Guid.NewGuid();
    private static readonly Guid Site = Guid.NewGuid();

    private string _tenantDb = null!;
    private string _mainDb = null!;
    private bool _tenantDown;
    private ServiceProvider _provider = null!;
    private IServiceScope _request = null!;
    private CatalogDbContext _catalog = null!;
    private ITenantMirror _mirror = null!;

    [SetUp]
    public async Task SetUp()
    {
        var catalogDb = TestContexts.NewDb();
        (_tenantDb, _mainDb, _tenantDown) = (TestContexts.NewDb(), TestContexts.NewDb(), false);
        var services = new ServiceCollection();
        services.AddDbContext<CatalogDbContext>(o => o.UseInMemoryDatabase(catalogDb));
        services.AddScoped(_ => TenantOverrideScope.TenantId != Tenant ? TestContexts.Cms(_mainDb)
            : _tenantDown ? throw new InvalidOperationException("down") : TestContexts.Cms(_tenantDb));
        _provider = services.BuildServiceProvider();
        _request = _provider.CreateScope();
        _catalog = _request.ServiceProvider.GetRequiredService<CatalogDbContext>();
        _mirror = Substitute.For<ITenantMirror>();
        _catalog.Tenants.Add(new TenantDTO { Id = Tenant, Name = "B", ConnectionString = "Host=tenant", State = TenantState.Active });
        _catalog.Sites.Add(new SiteDTO { Id = Site, TenantId = Tenant, Name = "B" });
        await _catalog.SaveChangesAsync();
    }

    [TearDown]
    public void TearDown()
    {
        _request.Dispose();
        _provider.Dispose();
    }

    /// <summary>The service as a request of the tenant whose content is <paramref name="requestDb"/> gets it.</summary>
    private SiteService Service(string requestDb)
        => new(_catalog, Substitute.For<ISiteRegistry>(), TestContexts.Cms(requestDb), null, _mirror,
            _provider.GetRequiredService<IServiceScopeFactory>());

    private static async Task AddContentAsync(string db, Guid site)
    {
        await using var content = TestContexts.Cms(db);
        content.Set<ContentNode>().Add(new ContentNode { Id = Guid.NewGuid(), SiteId = site, ContentTypeKey = "articles" });
        await content.SaveChangesAsync();
    }

    [Test]
    public async Task DeleteAsync_ContentInTheTenantsDatabase_IsRefusedFromAnotherTenant()
    {
        await AddContentAsync(_tenantDb, Site);

        var (success, error) = await Service(_mainDb).DeleteAsync(Site);

        Assert.That((success, error), Is.EqualTo((false, SiteService.HasContentMessage)));
        Assert.That(await _catalog.Sites.CountAsync(), Is.EqualTo(1));
        Assert.That(TenantOverrideScope.TenantId, Is.Null);
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task DeleteAsync_ContentOfADefaultTenantsSite_IsRefusedFromAnotherTenant(bool hasTenant)
    {
        var site = Guid.NewGuid();
        _catalog.Sites.Add(new SiteDTO { Id = site, TenantId = hasTenant ? TenantDefaults.DefaultTenantId : Guid.Empty, Name = "A" });
        await _catalog.SaveChangesAsync();
        await AddContentAsync(_mainDb, site);

        Assert.That((await Service(_tenantDb).DeleteAsync(site)).ErrorMessage, Is.EqualTo(SiteService.HasContentMessage));
    }

    [Test]
    public async Task DeleteAsync_NoContent_DeletesAndMirrors()
    {
        Assert.That((await Service(_mainDb).DeleteAsync(Site)).Success, Is.True);

        Assert.That(await _catalog.Sites.AnyAsync(), Is.False);
        await _mirror.Received(1).TryMirrorAsync(Tenant, Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task DeleteAsync_TheTenantsDatabaseIsDown_IsRefused()
    {
        _tenantDown = true;

        Assert.That(await Service(_mainDb).DeleteAsync(Site), Is.EqualTo((false, SiteService.UnreachableContentMessage)));
        Assert.That(await _catalog.Sites.CountAsync(), Is.EqualTo(1));
    }

    [Test]
    public async Task DeleteAsync_ATenantThatNeverHadADatabase_DeletesTheSite()
    {
        _tenantDown = true;
        (await _catalog.Tenants.SingleAsync()).ConnectionString = null;
        await _catalog.SaveChangesAsync();

        Assert.That((await Service(_mainDb).DeleteAsync(Site)).Success, Is.True);
    }

    [Test]
    public async Task DeleteAsync_WithoutScopes_ChecksTheGivenContentDatabase()
    {
        await AddContentAsync(_mainDb, Site);
        var sites = Substitute.For<ISiteRegistry>();

        var none = await new SiteService(_catalog, sites).DeleteAsync(Site);
        var content = await new SiteService(_catalog, sites, TestContexts.Cms(_mainDb)).DeleteAsync(Site);
        var deleted = await new SiteService(_catalog, sites, TestContexts.Cms(_tenantDb)).DeleteAsync(Site);

        Assert.Multiple(() =>
        {
            Assert.That(none.ErrorMessage, Is.EqualTo(SiteService.NoContentDatabaseMessage));
            Assert.That(content.ErrorMessage, Is.EqualTo(SiteService.HasContentMessage));
            Assert.That(deleted.Success, Is.True);
        });
    }
}
