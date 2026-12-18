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

    private async Task AddCultureAsync(Guid siteId, string culture, bool isDefault, int order, bool isPublic = true)
    {
        await using var ctx = TestContexts.Cms(_db);
        ctx.Set<SiteCultureDTO>().Add(new SiteCultureDTO
        {
            Id = Guid.NewGuid(),
            SiteId = siteId,
            Culture = culture,
            IsDefault = isDefault,
            IsPublic = isPublic,
            Order = order
        });
        await ctx.SaveChangesAsync();
    }

    [Test]
    public async Task Cultures_LoadsThePublicFlag()
    {
        var site = Guid.NewGuid();
        await AddSiteAsync(site, isDefault: true);
        await AddCultureAsync(site, "en-us", isDefault: true, order: 0);
        await AddCultureAsync(site, "es", isDefault: false, order: 1, isPublic: false);

        var cultures = NewRegistry().Cultures;

        Assert.That(cultures.Select(c => (c.Culture, c.IsPublic)), Is.EqualTo(new[]
        {
            ("en-us", true),
            ("es", false)
        }));
    }

    [Test]
    public async Task Cultures_LoadsThemDefaultFirstThenByOrder()
    {
        var site = Guid.NewGuid();
        await AddSiteAsync(site, isDefault: true);
        await AddCultureAsync(site, "fr", isDefault: false, order: 2);
        await AddCultureAsync(site, "en-us", isDefault: true, order: 1);
        await AddCultureAsync(site, "de", isDefault: false, order: 0);

        var cultures = NewRegistry().Cultures;

        Assert.That(cultures.Select(c => (c.Culture, c.IsDefault, c.Order)), Is.EqualTo(new[]
        {
            ("en-us", true, 1),
            ("de", false, 0),
            ("fr", false, 2)
        }));
    }

    [Test]
    public async Task Cultures_NoRows_IsEmptyAndMemoized()
    {
        var registry = NewRegistry();
        var before = registry.Cultures;
        var site = Guid.NewGuid();
        await AddSiteAsync(site, isDefault: true);
        await AddCultureAsync(site, "fr", isDefault: true, order: 0);

        // A default-only site keeps its empty answer (otherwise every public request would query the database).
        Assert.Multiple(() =>
        {
            Assert.That(before, Is.Empty);
            Assert.That(registry.Cultures, Is.Empty);
        });
    }

    [Test]
    public async Task Cultures_IsMemoizedOnceLoaded()
    {
        var site = Guid.NewGuid();
        await AddSiteAsync(site, isDefault: true);
        await AddCultureAsync(site, "fr", isDefault: true, order: 0);
        var registry = NewRegistry();
        _ = registry.Cultures;

        await using (var ctx = TestContexts.Cms(_db))
        {
            ctx.Set<SiteCultureDTO>().RemoveRange(ctx.Set<SiteCultureDTO>());
            await ctx.SaveChangesAsync();
        }

        Assert.That(registry.Cultures.Single().Culture, Is.EqualTo("fr"));
    }

    [Test]
    public async Task SetCultures_IsWhatCulturesReturnsWithoutReadingTheDatabase()
    {
        var registry = NewRegistry();
        var cultures = new[] { new SiteCultureInfo("fr", true, 0) };

        registry.SetCultures(cultures);

        Assert.That(registry.Cultures, Is.SameAs(cultures));
    }

    [Test]
    public void SetCultures_Null_Throws()
        => Assert.That(() => NewRegistry().SetCultures(null!), Throws.ArgumentNullException);
}
