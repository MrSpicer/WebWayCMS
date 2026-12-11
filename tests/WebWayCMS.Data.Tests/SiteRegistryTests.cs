using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

using NUnit.Framework;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Sites;

namespace WebWayCMS.Data.Tests;

[TestFixture]
public class SiteRegistryTests
{
    private string _db = null!;
    private ServiceProvider _services = null!;

    [SetUp]
    public void SetUp()
    {
        _db = TestContexts.NewDb();
        var db = _db;
        _services = new ServiceCollection()
            .AddScoped(_ => TestContexts.Cms(db))
            .BuildServiceProvider();
    }

    [TearDown]
    public void TearDown() => _services.Dispose();

    private SiteRegistry NewRegistry() => new(_services.GetRequiredService<IServiceScopeFactory>());

    private async Task AddSiteAsync(Guid id, bool isDefault)
    {
        await using var ctx = TestContexts.Cms(_db);
        ctx.Set<SiteDTO>().Add(new SiteDTO { Id = id, Name = "S", IsDefault = isDefault });
        await ctx.SaveChangesAsync();
    }

    [Test]
    public void Constructor_NullScopeFactory_Throws()
        => Assert.That(() => new SiteRegistry(null!), Throws.ArgumentNullException);

    [Test]
    public async Task DefaultSiteId_LoadsTheDefaultSite()
    {
        var site = Guid.NewGuid();
        await AddSiteAsync(Guid.NewGuid(), isDefault: false);
        await AddSiteAsync(site, isDefault: true);

        Assert.That(NewRegistry().DefaultSiteId, Is.EqualTo(site));
    }

    [Test]
    public async Task DefaultSiteId_NoSite_IsNullAndNotMemoized()
    {
        var registry = NewRegistry();
        var before = registry.DefaultSiteId;
        var site = Guid.NewGuid();
        await AddSiteAsync(site, isDefault: true);

        Assert.Multiple(() =>
        {
            Assert.That(before, Is.Null);
            Assert.That(registry.DefaultSiteId, Is.EqualTo(site));
        });
    }

    [Test]
    public async Task DefaultSiteId_IsMemoizedOnceFound()
    {
        var site = Guid.NewGuid();
        await AddSiteAsync(site, isDefault: true);
        var registry = NewRegistry();
        _ = registry.DefaultSiteId;

        await using (var ctx = TestContexts.Cms(_db))
        {
            ctx.Set<SiteDTO>().RemoveRange(ctx.Set<SiteDTO>());
            await ctx.SaveChangesAsync();
        }

        Assert.That(registry.DefaultSiteId, Is.EqualTo(site));
    }

    [Test]
    public void SetDefaultSite_IsWhatDefaultSiteIdReturns()
    {
        var site = Guid.NewGuid();
        var registry = NewRegistry();

        registry.SetDefaultSite(site);

        Assert.That(registry.DefaultSiteId, Is.EqualTo(site));
    }

    [Test]
    public void SetDefaultSite_EmptyId_Throws()
        => Assert.That(() => NewRegistry().SetDefaultSite(Guid.Empty), Throws.ArgumentException);
}
