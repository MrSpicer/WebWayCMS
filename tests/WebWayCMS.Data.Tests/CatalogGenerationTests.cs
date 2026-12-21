using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Caching;
using WebWayCMS.Data.Services.Tenancy;

namespace WebWayCMS.Data.Tests;

/// <summary>How every host hears of a change in the catalog.</summary>
[TestFixture]
public class CatalogGenerationTests
{
    private CmsCacheGeneration _generation = null!;
    private ICatalogGenerationStore _store = null!;
    private int _changes;

    [SetUp]
    public void SetUp()
    {
        _changes = 0;
        _generation = new CmsCacheGeneration();
        _generation.CatalogChanged += () => _changes++;
        _store = Substitute.For<ICatalogGenerationStore>();
        _store.BumpAsync(Arg.Any<CancellationToken>()).Returns((true, 1L, null));
    }

    private CatalogDbContext Catalog() => new(new DbContextOptionsBuilder<CatalogDbContext>()
        .UseInMemoryDatabase(TestContexts.NewDb())
        .AddInterceptors(new CatalogChangeInterceptor(_store, _generation)).Options);

    [Test]
    public void AdvanceCatalog_MovesEveryTenantsKey_OncePerStamp()
    {
        var tenant = Guid.NewGuid();
        var (main, own) = (_generation.KeyFor(null), _generation.KeyFor(tenant));

        _generation.AdvanceCatalog(3);
        var (movedMain, movedOwn) = (_generation.KeyFor(null), _generation.KeyFor(tenant));
        _generation.AdvanceCatalog(3);
        _generation.AdvanceCatalog(2);

        Assert.Multiple(() =>
        {
            Assert.That(movedMain, Is.Not.EqualTo(main));
            Assert.That(movedOwn, Is.Not.EqualTo(own));
            Assert.That(_changes, Is.EqualTo(1), "a stamp already seen changes nothing");
            Assert.That(_generation.KeyFor(tenant), Is.EqualTo(movedOwn));
        });

        _generation.AdvanceCatalog(null);
        Assert.That(_changes, Is.EqualTo(2), "a change whose stamp could not be written still counts here");
        Assert.That(_generation.KeyFor(tenant), Is.Not.EqualTo(movedOwn));
    }

    [Test]
    public void TheDefaultTenant_NamedOrNot_IsOneBucket()
    {
        _generation.Advance(TenantDefaults.DefaultTenantId, 4);
        _generation.AdvanceLocal(TenantDefaults.DefaultTenantId);

        Assert.Multiple(() =>
        {
            Assert.That(_generation.Current, Is.EqualTo(4));
            Assert.That(_generation.CurrentFor(TenantDefaults.DefaultTenantId), Is.EqualTo(4));
            Assert.That(_generation.KeyFor(TenantDefaults.DefaultTenantId), Is.EqualTo(_generation.Key));
        });
    }

    [Test]
    public void Interceptor_NullArguments_Throw()
    {
        Assert.That(() => new CatalogChangeInterceptor(null!, _generation), Throws.ArgumentNullException);
        Assert.That(() => new CatalogChangeInterceptor(_store, null!), Throws.ArgumentNullException);
    }

    private static object[] CatalogRows =>
    [
        new TenantDTO { Id = Guid.NewGuid(), Name = "T" },
        new SiteDTO { Id = Guid.NewGuid(), Name = "S" },
        new SiteHostnameDTO { Id = Guid.NewGuid(), Hostname = "a.example.com" },
        new SiteCultureDTO { Id = Guid.NewGuid(), Culture = "fr" },
        new SiteSettingDTO { Id = Guid.NewGuid(), Key = "Smtp:Host" }
    ];

    [TestCaseSource(nameof(CatalogRows))]
    public async Task ACatalogRowChanges_MovesTheStamp(object row)
    {
        await using var catalog = Catalog();
        catalog.Add(row);

        await catalog.SaveChangesAsync();
        await catalog.SaveChangesAsync();

        await _store.Received(1).BumpAsync(Arg.Any<CancellationToken>());
        Assert.That(_changes, Is.EqualTo(1));
    }

    [Test]
    public void SynchronousSave_AndDelete_MoveTheStamp()
    {
        using var catalog = Catalog();
        var tenant = new TenantDTO { Id = Guid.NewGuid(), Name = "T" };
        catalog.Add(tenant);
        catalog.SaveChanges();
        catalog.Remove(tenant);
        _store.BumpAsync(Arg.Any<CancellationToken>()).Returns((false, (long?)null, "down"));
        catalog.SaveChanges();

        Assert.That(_changes, Is.EqualTo(2));
    }

    [Test]
    public async Task AKeyRingChange_DoesNot()
    {
        await using var catalog = Catalog();
        catalog.DataProtectionKeys.Add(new DataProtectionKey { FriendlyName = "k" });

        await catalog.SaveChangesAsync();

        await _store.DidNotReceiveWithAnyArgs().BumpAsync(default);
    }

    [Test]
    public async Task Store_UsesItsOwnRowOfTheMainDatabase()
    {
        var (main, tenantDb, tenant) = (TestContexts.NewDb(), TestContexts.NewDb(), Guid.NewGuid());
        await using (var context = TestContexts.Cms(main))
        {
            context.AddRange(new CacheGenerationDTO { Id = 1, Value = 5 }, new CacheGenerationDTO { Id = 2, Value = 9 });
            await context.SaveChangesAsync();
        }
        var asked = new List<Guid?>();
        var services = new ServiceCollection();
        services.AddScoped(_ =>
        {
            asked.Add(TenantOverrideScope.TenantId);
            return TestContexts.Cms(TenantOverrideScope.TenantId == tenant ? tenantDb : main);
        });
        await using var provider = services.BuildServiceProvider();
        var store = new CatalogGenerationStore(provider.GetRequiredService<IServiceScopeFactory>());

        using var _ = TenantOverrideScope.Use(tenant);
        var read = await store.ReadAsync();
        // The InMemory provider can't run the raw upsert.
        var bumped = await store.BumpAsync();

        Assert.Multiple(() =>
        {
            Assert.That(read, Is.EqualTo(9));
            Assert.That(bumped.Success, Is.False);
            Assert.That(asked, Is.Not.Empty.And.All.EqualTo(TenantDefaults.DefaultTenantId));
            Assert.That(TenantOverrideScope.TenantId, Is.EqualTo(tenant));
        });
    }

    [Test]
    public void AdvanceCatalog_WithNobodyListening_Moves()
    {
        var generation = new CmsCacheGeneration();
        var before = generation.Key;

        generation.AdvanceCatalog(1);

        Assert.That(generation.Key, Is.Not.EqualTo(before));
    }

    [Test]
    public async Task APermissionRuleChange_MovesTheStamp()
    {
        await using var catalog = Catalog();
        catalog.Add(new PermissionRuleDTO { Id = Guid.NewGuid(), RoleName = "Editor", Permission = "content.edit" });

        await catalog.SaveChangesAsync();

        await _store.Received(1).BumpAsync(Arg.Any<CancellationToken>());
        Assert.That(_changes, Is.EqualTo(1));
    }
}
