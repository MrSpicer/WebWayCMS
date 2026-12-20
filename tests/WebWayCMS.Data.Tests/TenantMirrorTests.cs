using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Caching;
using WebWayCMS.Data.Services.Settings;
using WebWayCMS.Data.Services.Tenancy;

namespace WebWayCMS.Data.Tests;

/// <summary>The mirror on two databases: the catalog's and, through the tenant's scope, the tenant's own.</summary>
[TestFixture]
public class TenantMirrorTests
{
    private static readonly Guid Tenant = Guid.NewGuid();
    private static readonly Guid Site = Guid.NewGuid();

    private readonly EphemeralDataProtectionProvider _catalogKeys = new();
    private readonly EphemeralDataProtectionProvider _tenantKeys = new();
    private ServiceProvider _provider = null!;
    private ITenantConnectionResolver _connections = null!;
    private ICacheGenerationStore _generation = null!;
    private Guid? _bumpedTenant;
    private string _tenantDb = null!;

    [SetUp]
    public void SetUp()
    {
        var (catalogDb, mainDb) = (TestContexts.NewDb(), TestContexts.NewDb());
        _tenantDb = TestContexts.NewDb();
        var services = new ServiceCollection();
        services.AddDbContext<CatalogDbContext>(o => o.UseInMemoryDatabase(catalogDb));
        services.AddDbContext<CmsDbContext>(o => o.UseInMemoryDatabase(TenantOverrideScope.TenantId == Tenant ? _tenantDb : mainDb));
        _provider = services.BuildServiceProvider();
        _connections = Substitute.For<ITenantConnectionResolver>();
        _connections.MainConnectionString.Returns("Host=main");
        _connections.ResolveAsync(Tenant, Arg.Any<CancellationToken>()).Returns("Host=tenant");
        _bumpedTenant = null;
        _generation = Substitute.For<ICacheGenerationStore>();
        _generation.BumpAsync(Arg.Any<CancellationToken>()).Returns(_ =>
        {
            _bumpedTenant = TenantOverrideScope.TenantId;
            return (true, 1L, null);
        });
    }

    [TearDown]
    public void TearDown() => _provider.Dispose();

    private TenantMirror Mirror()
    {
        var tenantProtection = Substitute.For<ITenantDataProtection>();
        tenantProtection.GetAsync(Tenant, "Host=tenant", Arg.Any<CancellationToken>()).Returns(_tenantKeys);
        return new TenantMirror(_provider.GetRequiredService<IServiceScopeFactory>(), _connections, _catalogKeys, tenantProtection, _generation);
    }

    private async Task CatalogAsync(Action<CatalogDbContext> change)
    {
        using var scope = _provider.CreateScope();
        var catalog = scope.ServiceProvider.GetRequiredService<CatalogDbContext>();
        change(catalog);
        await catalog.SaveChangesAsync();
    }

    private Task AddSiteAsync() => CatalogAsync(c => c.Sites.AddRange(
        new SiteDTO
        {
            Id = Site,
            TenantId = Tenant,
            Name = "B",
            Hostnames = [new() { Id = Guid.NewGuid(), Hostname = "b.example.com", IsPrimary = true, Kind = SiteHostnameKind.Public }],
            Cultures = [new() { Id = Guid.NewGuid(), Culture = "en-us", IsDefault = true }]
        },
        new SiteDTO { Id = Guid.NewGuid(), TenantId = TenantDefaults.DefaultTenantId, Name = "Other tenant's" }));

    private CmsDbContext TenantDatabase()
        => new(new DbContextOptionsBuilder<CmsDbContext>().UseInMemoryDatabase(_tenantDb).Options);

    [Test]
    public async Task MirrorAsync_CopiesTheTenantsSites_AndMovesItsCacheStamp()
    {
        await AddSiteAsync();

        await Mirror().MirrorAsync(Tenant);

        using var tenant = TenantDatabase();
        var site = await tenant.Set<SiteDTO>().Include(s => s.Hostnames).Include(s => s.Cultures).SingleAsync();
        Assert.Multiple(() =>
        {
            Assert.That((site.Id, site.TenantId, site.Name), Is.EqualTo((Site, Tenant, "B")));
            Assert.That(site.Hostnames.Select(h => (h.Hostname, h.IsPrimary, h.Kind)), Is.EqualTo(new[] { ("b.example.com", true, SiteHostnameKind.Public) }));
            Assert.That(site.Cultures.Select(c => (c.Culture, c.IsDefault)), Is.EqualTo(new[] { ("en-us", true) }));
            Assert.That(_bumpedTenant, Is.EqualTo(Tenant), "the tenant's stamp, not the default tenant's");
            Assert.That(TenantOverrideScope.TenantId, Is.Null);
        });
    }

    [Test]
    public async Task MirrorAsync_Again_ReplacesHostnamesCulturesAndSettings()
    {
        await AddSiteAsync();
        await CatalogAsync(c => c.SiteSettings.Add(new SiteSettingDTO { Id = Guid.NewGuid(), Scope = SiteSettingScope.Site, ScopeId = Site, Key = "Robots:ExtraDisallow", Value = "/old" }));
        await Mirror().MirrorAsync(Tenant);
        await CatalogAsync(c =>
        {
            c.SiteHostnames.Add(new SiteHostnameDTO { Id = Guid.NewGuid(), SiteId = Site, Hostname = "b2.example.com" });
            c.SiteSettings.Single().Value = "/new";
            c.Sites.Single(s => s.Id == Site).Name = "Renamed";
        });

        await Mirror().MirrorAsync(Tenant);

        using var tenant = TenantDatabase();
        Assert.Multiple(() =>
        {
            Assert.That(tenant.Set<SiteDTO>().Single().Name, Is.EqualTo("Renamed"));
            Assert.That(tenant.Set<SiteHostnameDTO>().Select(h => h.Hostname), Is.EquivalentTo(new[] { "b.example.com", "b2.example.com" }));
            Assert.That(tenant.Set<SiteCultureDTO>().Count(), Is.EqualTo(1));
            Assert.That(tenant.Set<SiteSettingDTO>().Single().Value, Is.EqualTo("/new"));
        });
    }

    [Test]
    public async Task MirrorAsync_ProtectsSecretsWithTheTenantsKeys_AndSkipsOtherTenantsSettings()
    {
        await AddSiteAsync();
        var secret = _catalogKeys.CreateProtector(SiteSettings.ProtectorPurpose).Protect("hunter2");
        await CatalogAsync(c => c.SiteSettings.AddRange(
            new SiteSettingDTO { Id = Guid.NewGuid(), Scope = SiteSettingScope.Tenant, ScopeId = Tenant, Key = "Smtp:Password", Value = secret, IsSecret = true },
            new SiteSettingDTO { Id = Guid.NewGuid(), Scope = SiteSettingScope.Tenant, ScopeId = TenantDefaults.DefaultTenantId, Key = "Smtp:Host", Value = "other" }));

        await Mirror().MirrorAsync(Tenant);

        using var tenant = TenantDatabase();
        var row = tenant.Set<SiteSettingDTO>().Single();
        Assert.That(_tenantKeys.CreateProtector(SiteSettings.ProtectorPurpose).Unprotect(row.Value), Is.EqualTo("hunter2"));
    }

    [Test]
    public async Task MirrorAsync_ATenantWithoutItsOwnDatabase_WritesNothing()
    {
        var (blank, main) = (Guid.NewGuid(), Guid.NewGuid());
        _connections.ResolveAsync(blank, Arg.Any<CancellationToken>()).Returns(" ");
        _connections.ResolveAsync(main, Arg.Any<CancellationToken>()).Returns("Host=main");

        foreach (var id in new[] { Guid.Empty, TenantDefaults.DefaultTenantId, blank, main })
            await Mirror().MirrorAsync(id);

        await _generation.DidNotReceive().BumpAsync(Arg.Any<CancellationToken>());
    }

    private Task AddTenantAsync(TenantState state)
        => CatalogAsync(c => c.Tenants.Add(new TenantDTO { Id = Tenant, Name = "B", ConnectionString = "x", State = state }));

    [Test]
    public async Task TryMirrorAsync_ActiveTenant_IsMirrored()
    {
        await AddSiteAsync();
        await AddTenantAsync(TenantState.Active);

        await Mirror().TryMirrorAsync(Tenant);

        using var tenant = TenantDatabase();
        Assert.That(tenant.Set<SiteDTO>().Count(), Is.EqualTo(1));
    }

    [TestCase(TenantState.Unavailable)]
    [TestCase(TenantState.Disabled)]
    public async Task TryMirrorAsync_InactiveTenant_DoesNotOpenItsDatabase(TenantState state)
    {
        await AddTenantAsync(state);

        foreach (var id in new[] { Guid.Empty, TenantDefaults.DefaultTenantId, Tenant })
            await Mirror().TryMirrorAsync(id);

        await _connections.DidNotReceiveWithAnyArgs().ResolveAsync(default, default);
    }

    [Test]
    public async Task TryMirrorAsync_TheDatabaseFails_DoesNotThrow_ButMirrorAsyncDoes()
    {
        await AddTenantAsync(TenantState.Active);
        _connections.ResolveAsync(Tenant, Arg.Any<CancellationToken>()).Returns<Task<string>>(_ => throw new InvalidOperationException("down"));

        Assert.That(() => Mirror().TryMirrorAsync(Tenant), Throws.Nothing);
        Assert.That(() => Mirror().MirrorAsync(Tenant), Throws.InvalidOperationException);
    }

    [Test]
    public void Constructor_NullArguments_Throw()
    {
        var scopes = _provider.GetRequiredService<IServiceScopeFactory>();
        var protection = Substitute.For<ITenantDataProtection>();
        Assert.Multiple(() =>
        {
            Assert.That(() => new TenantMirror(null!, _connections, _catalogKeys, protection, _generation), Throws.ArgumentNullException);
            Assert.That(() => new TenantMirror(scopes, null!, _catalogKeys, protection, _generation), Throws.ArgumentNullException);
            Assert.That(() => new TenantMirror(scopes, _connections, null!, protection, _generation), Throws.ArgumentNullException);
            Assert.That(() => new TenantMirror(scopes, _connections, _catalogKeys, null!, _generation), Throws.ArgumentNullException);
            Assert.That(() => new TenantMirror(scopes, _connections, _catalogKeys, protection, null!), Throws.ArgumentNullException);
        });
    }
}
