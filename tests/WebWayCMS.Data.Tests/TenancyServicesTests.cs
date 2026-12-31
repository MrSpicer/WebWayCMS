using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Caching;
using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Data.Services.Tenancy;

namespace WebWayCMS.Data.Tests;

[TestFixture]
public class TenancyServicesTests
{
    private static ServiceProvider CatalogProvider(string db, string connection = "Host=main")
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:DefaultConnection"] = connection
        }).Build();
        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(config);
        services.AddDbContext<CatalogDbContext>(o => o.UseInMemoryDatabase(db));
        return services.BuildServiceProvider();
    }

    [Test]
    public async Task TenantConnectionResolver_ResolvesDefaultCachedAndUnknownTenants()
    {
        var db = TestContexts.NewDb();
        using var provider = CatalogProvider(db);
        var custom = Guid.NewGuid();
        using (var scope = provider.CreateScope())
        {
            var catalog = scope.ServiceProvider.GetRequiredService<CatalogDbContext>();
            catalog.Tenants.AddRange(
                new TenantDTO { Id = TenantDefaults.DefaultTenantId, Name = "D", IsDefault = true },
                new TenantDTO { Id = custom, Name = "C", ConnectionString = "Host=custom" });
            await catalog.SaveChangesAsync();
        }
        var resolver = new TenantConnectionResolver(provider.GetRequiredService<IServiceScopeFactory>(), provider);

        Assert.Multiple(async () =>
        {
            Assert.That(resolver.MainConnectionString, Is.EqualTo("Host=main"));
            Assert.That(await resolver.ResolveAsync(null), Is.EqualTo("Host=main"));
            Assert.That(await resolver.ResolveAsync(TenantDefaults.DefaultTenantId), Is.EqualTo("Host=main"));
            Assert.That(await resolver.ResolveAsync(custom), Is.EqualTo("Host=custom"));
            Assert.That(await resolver.ResolveAsync(custom), Is.EqualTo("Host=custom"), "cached");
            Assert.That(await resolver.ResolveAsync(Guid.NewGuid()), Is.EqualTo("Host=main"));
            resolver.Invalidate(custom);
        });
        using var noConfig = new ServiceCollection().BuildServiceProvider();
        Assert.That(() => new TenantConnectionResolver(noConfig.GetRequiredService<IServiceScopeFactory>(), noConfig).MainConnectionString, Is.EqualTo(string.Empty));
    }

    [Test]
    public async Task TenantConnectionResolver_Isolated_UsesServedConnections()
    {
        var tenant = Guid.NewGuid();
        var services = new ServiceCollection();
        Microsoft.Extensions.DependencyInjection.ServiceCollectionServiceExtensions.AddSingleton<Microsoft.Extensions.Options.IOptions<WebWayCMS.TenancyOptions>>(
            services, Microsoft.Extensions.Options.Options.Create(new WebWayCMS.TenancyOptions
            {
                Mode = "Isolated",
                Tenants = [new WebWayCMS.TenancyOptions.ServedTenant { TenantId = tenant, ConnectionString = "Host=served" }]
            }));
        using var provider = services.BuildServiceProvider();
        var resolver = new TenantConnectionResolver(provider.GetRequiredService<IServiceScopeFactory>(), provider);
        var scoped = new IsolatedScopedTenantConnectionResolver(resolver,
            provider.GetRequiredService<Microsoft.Extensions.Options.IOptions<WebWayCMS.TenancyOptions>>());
        Assert.Multiple(async () =>
        {
            Assert.That(resolver.MainConnectionString, Is.EqualTo("Host=served"));
            Assert.That(await resolver.ResolveAsync(tenant), Is.EqualTo("Host=served"));
            Assert.That(await resolver.ResolveAsync(Guid.NewGuid()), Is.EqualTo("Host=served"));
            Assert.That(scoped.Resolve(tenant), Is.EqualTo("Host=served"));
            Assert.That(scoped.Resolve(null), Is.EqualTo("Host=served"));
            Assert.That(() => new IsolatedScopedTenantConnectionResolver(null!), Throws.ArgumentNullException);
            Assert.That(new IsolatedScopedTenantConnectionResolver(resolver).Resolve(tenant), Is.EqualTo("Host=served"));
        });
    }

    [Test]
    public void TenantConnectionResolver_NullArgs_Throw()
    {
        using var provider = CatalogProvider(TestContexts.NewDb());
        Assert.Multiple(() =>
        {
            Assert.That(() => new TenantConnectionResolver(null!, provider), Throws.ArgumentNullException);
            Assert.That(() => new TenantConnectionResolver(provider.GetRequiredService<IServiceScopeFactory>(), null!), Throws.ArgumentNullException);
        });
    }

    [Test]
    public async Task ScopedTenantConnectionResolver_UsesMainForDefaultOrMissing_AndTenantStringOtherwise()
    {
        var db = TestContexts.NewDb();
        using var provider = CatalogProvider(db);
        var custom = Guid.NewGuid();
        using (var scope = provider.CreateScope())
        {
            var catalog = scope.ServiceProvider.GetRequiredService<CatalogDbContext>();
            catalog.Tenants.Add(new TenantDTO { Id = custom, Name = "C", ConnectionString = "Host=custom" });
            await catalog.SaveChangesAsync();
        }
        using var scope2 = provider.CreateScope();
        var catalog2 = scope2.ServiceProvider.GetRequiredService<CatalogDbContext>();
        var main = Substitute.For<ITenantConnectionResolver>();
        main.MainConnectionString.Returns("Host=main");
        var resolver = new ScopedTenantConnectionResolver(catalog2, main);

        Assert.Multiple(() =>
        {
            Assert.That(resolver.Resolve(null), Is.EqualTo("Host=main"));
            Assert.That(resolver.Resolve(TenantDefaults.DefaultTenantId), Is.EqualTo("Host=main"));
            Assert.That(resolver.Resolve(custom), Is.EqualTo("Host=custom"));
            Assert.That(resolver.Resolve(Guid.NewGuid()), Is.EqualTo("Host=main"));
        });
    }

    [Test]
    public void ScopedTenantConnectionResolver_NullArgs_Throw()
    {
        using var provider = CatalogProvider(TestContexts.NewDb());
        using var scope = provider.CreateScope();
        var catalog = scope.ServiceProvider.GetRequiredService<CatalogDbContext>();
        Assert.Multiple(() =>
        {
            Assert.That(() => new ScopedTenantConnectionResolver(null!, Substitute.For<ITenantConnectionResolver>()), Throws.ArgumentNullException);
            Assert.That(() => new ScopedTenantConnectionResolver(catalog, null!), Throws.ArgumentNullException);
        });
    }

    [Test]
    public void TenantContext_UsesOverrideScopeRequestAndDefaults()
    {
        var site = Guid.NewGuid();
        var tenant = Guid.NewGuid();
        var siteContext = Substitute.For<ISiteContext>();
        siteContext.SiteId.Returns(site);
        var scope = new SiteScope();
        var http = new HttpContextAccessor();
        var registry = Substitute.For<ISiteRegistry>();
        registry.TenantOfSite(site).Returns(tenant);
        var context = new TenantContext(siteContext, scope, http, registry);

        Assert.That(context.TenantId, Is.EqualTo(TenantDefaults.DefaultTenantId), "boot/no context");

        http.HttpContext = new DefaultHttpContext();
        Assert.That(context.TenantId, Is.EqualTo(tenant));
        Assert.That(context.IsDefault, Is.False);

        using (scope.Use(site))
            Assert.That(context.TenantId, Is.EqualTo(tenant));
        using (scope.UseNoSite())
            Assert.That(context.TenantId, Is.EqualTo(TenantDefaults.DefaultTenantId));
        using (TenantOverrideScope.Use(Guid.NewGuid()))
            Assert.That(context.TenantId, Is.Not.EqualTo(TenantDefaults.DefaultTenantId));

        registry.TenantOfSite(site).Returns(TenantDefaults.DefaultTenantId);
        Assert.That(context.IsDefault, Is.True);
        registry.TenantOfSite(site).Returns((Guid?)null);
        Assert.That(context.TenantId, Is.EqualTo(TenantDefaults.DefaultTenantId));
    }

    [Test]
    public void TenantContext_NullArgs_Throw()
    {
        var siteContext = Substitute.For<ISiteContext>();
        var scope = new SiteScope();
        var http = new HttpContextAccessor();
        var registry = Substitute.For<ISiteRegistry>();
        Assert.Multiple(() =>
        {
            Assert.That(() => new TenantContext(null!, scope, http, registry), Throws.ArgumentNullException);
            Assert.That(() => new TenantContext(siteContext, null!, http, registry), Throws.ArgumentNullException);
            Assert.That(() => new TenantContext(siteContext, scope, null!, registry), Throws.ArgumentNullException);
            Assert.That(() => new TenantContext(siteContext, scope, http, null!), Throws.ArgumentNullException);
        });
    }

    [Test]
    public async Task TenantService_CrudAndProvisioning()
    {
        var db = TestContexts.NewDb();
        using var provider = CatalogProvider(db);
        var provisioner = Substitute.For<ITenantProvisioner>();
        provisioner.ProvisionAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(true);
        using var scope = provider.CreateScope();
        var catalog = scope.ServiceProvider.GetRequiredService<CatalogDbContext>();
        catalog.Tenants.Add(new TenantDTO { Id = TenantDefaults.DefaultTenantId, Name = "Default", IsDefault = true });
        await catalog.SaveChangesAsync();
        var service = new TenantService(catalog, provisioner);

        var created = await service.CreateAsync("  New  ", "Host=x");
        var list = await service.ListAsync();
        var got = await service.GetAsync(created.Id);

        Assert.Multiple(() =>
        {
            Assert.That(list.Count, Is.EqualTo(2));
            Assert.That(got!.Name, Is.EqualTo("New"));
        });
        Assert.That(() => service.UpdateAsync(null!), Throws.ArgumentNullException);
        Assert.That((await service.CreateAsync("Another", null)).ConnectionString, Is.Null);
        await provisioner.Received(1).ProvisionAsync(created.Id, Arg.Any<CancellationToken>());

        var badName = new TenantDTO { Id = created.Id, Name = " " };
        Assert.That((await service.UpdateAsync(badName)).Success, Is.False);
        Assert.That((await service.UpdateAsync(new TenantDTO { Id = Guid.NewGuid(), Name = "x" })).Success, Is.False);
        Assert.That((await service.UpdateAsync(new TenantDTO { Id = created.Id, Name = "Renamed", ConnectionString = "" })).Success, Is.True);
        Assert.That((await service.UpdateAsync(new TenantDTO { Id = TenantDefaults.DefaultTenantId, Name = "D2", ConnectionString = "ignored" })).Success, Is.True);

        Assert.That((await service.SetStateAsync(Guid.NewGuid(), TenantState.Active)).Success, Is.False);
        Assert.That((await service.SetStateAsync(TenantDefaults.DefaultTenantId, TenantState.Disabled)).Success, Is.False);
        Assert.That((await service.SetStateAsync(created.Id, TenantState.Disabled)).Success, Is.True);
        Assert.That((await service.SetStateAsync(created.Id, TenantState.Active)).Success, Is.True);
        await provisioner.Received(2).ProvisionAsync(created.Id, Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task TenantService_Rename_KeepsTheStoredConnectionReadable()
    {
        using var provider = CatalogProvider(TestContexts.NewDb());
        using var scope = provider.CreateScope();
        var keys = new Microsoft.AspNetCore.DataProtection.EphemeralDataProtectionProvider();
        var service = new TenantService(scope.ServiceProvider.GetRequiredService<CatalogDbContext>(), Substitute.For<ITenantProvisioner>(), keys);
        var id = (await service.CreateAsync("B", "Host=b")).Id;
        async Task<string> Connection() => TenantConnectionSecret.Unprotect(keys, (await service.GetAsync(id))!.ConnectionString!);

        // What update_tenant does with only a name.
        await service.UpdateAsync((await service.GetAsync(id))! with { Name = "Renamed" });
        Assert.That(await Connection(), Is.EqualTo("Host=b"));

        await service.UpdateAsync((await service.GetAsync(id))! with { ConnectionString = "Host=moved" });
        Assert.That(await Connection(), Is.EqualTo("Host=moved"));
    }

    [Test]
    public async Task TenantService_CreateBlankName_Throws()
    {
        using var provider = CatalogProvider(TestContexts.NewDb());
        using var scope = provider.CreateScope();
        var catalog = scope.ServiceProvider.GetRequiredService<CatalogDbContext>();
        var service = new TenantService(catalog, Substitute.For<ITenantProvisioner>());
        Assert.That(async () => await service.CreateAsync(" ", null), Throws.ArgumentException);
        Assert.Multiple(() =>
        {
            Assert.That(() => new TenantService(null!, Substitute.For<ITenantProvisioner>()), Throws.ArgumentNullException);
            Assert.That(() => new TenantService(catalog, null!), Throws.ArgumentNullException);
        });
    }

    [Test]
    public async Task SiteRegistry_ReportsTenantsAndTheirSites()
    {
        var db = TestContexts.NewDb();
        var tenant = Guid.NewGuid();
        var provider = new ServiceCollection().AddScoped(_ =>
        {
            var options = new DbContextOptionsBuilder<CatalogDbContext>().UseInMemoryDatabase(db).Options;
            return new CatalogDbContext(options);
        }).BuildServiceProvider();
        using (var scope = provider.CreateScope())
        {
            var catalog = scope.ServiceProvider.GetRequiredService<CatalogDbContext>();
            catalog.Tenants.Add(new TenantDTO { Id = tenant, Name = "T", IsDefault = true });
            var site = Guid.NewGuid();
            catalog.Sites.Add(new SiteDTO { Id = site, Name = "S", IsDefault = true, TenantId = tenant });
            catalog.Sites.Add(new SiteDTO { Id = Guid.NewGuid(), Name = "O", TenantId = Guid.NewGuid() });
            catalog.SiteHostnames.Add(new SiteHostnameDTO { Id = Guid.NewGuid(), SiteId = site, Hostname = "b.example", IsPrimary = false });
            catalog.SiteHostnames.Add(new SiteHostnameDTO { Id = Guid.NewGuid(), SiteId = site, Hostname = "a.example", IsPrimary = true });
            await catalog.SaveChangesAsync();
        }
        var registry = new SiteRegistry(provider.GetRequiredService<IServiceScopeFactory>());
        Assert.Multiple(() =>
        {
            Assert.That(registry.DefaultTenantId, Is.EqualTo(tenant));
            Assert.That(registry.TenantIds, Does.Contain(tenant));
            Assert.That(registry.SiteIds.Count, Is.EqualTo(2));
            Assert.That(registry.TenantOfSite(registry.SiteIds[0]), Is.EqualTo(tenant));
            Assert.That(registry.SiteIdsOfTenant(tenant), Is.EqualTo(new[] { registry.SiteIds[0] }));
            Assert.That(registry.TenantOfSite(null), Is.Null);
            Assert.That(registry.TenantOfSite(registry.SiteIds[1]), Is.Not.EqualTo(tenant));
            Assert.That(registry.PrimaryHostname(registry.SiteIds[0]), Is.EqualTo("a.example"));
            Assert.That(registry.PrimaryHostname(null), Is.Null);
            Assert.That((registry.PublicHostname(null), registry.AdminHostname(null)), Is.EqualTo(((string?)null, (string?)null)));
            Assert.That(registry.PublicHostname(registry.SiteIds[0]), Is.EqualTo("a.example"));
        });
        provider.Dispose();
    }

    [Test]
    public void SiteResolver_ServedScope_RefusesUnservedSiteOrTenant()
    {
        var site = Guid.NewGuid();
        var tenant = Guid.NewGuid();
        var registry = Substitute.For<ISiteRegistry>();
        registry.FindHostname("a.test").Returns(new SiteHostnameInfo(site, SiteHostnameKind.Both));
        registry.TenantOfSite(site).Returns(tenant);
        registry.DefaultSiteId.Returns(site);
        var options = Options.Create(new SiteOptions());
        var servedSite = new SiteResolver(registry, options, Options.Create(new TenancyOptions { Served = [site.ToString()] }));
        var servedTenant = new SiteResolver(registry, options, Options.Create(new TenancyOptions { Served = [tenant.ToString()] }));
        var servedOther = new SiteResolver(registry, options, Options.Create(new TenancyOptions { Served = [Guid.NewGuid().ToString()] }));
        var invalid = new SiteResolver(registry, options, Options.Create(new TenancyOptions { Served = ["nope"] }));

        Assert.Multiple(() =>
        {
            Assert.That(servedSite.Resolve(new HostString("a.test")).IsRefused, Is.False);
            Assert.That(servedTenant.Resolve(new HostString("a.test")).IsRefused, Is.False);
            Assert.That(servedOther.Resolve(new HostString("a.test")).IsRefused, Is.True);
            Assert.That(invalid.Resolve(new HostString("a.test")).IsRefused, Is.False);
            Assert.That(servedOther.Resolve(new HostString("unknown.test")).IsRefused, Is.True);
            Assert.That(servedSite.Resolve(new HostString("unknown.test")).IsRefused, Is.False);
            Assert.That(new SiteResolver(registry, Options.Create(new SiteOptions()), Options.Create(new TenancyOptions
            {
                Served = [Guid.NewGuid().ToString()]
            })).Resolve(new HostString("a.test:8080")).IsRefused, Is.True, "port fallback with no tenant");
        });
        var noTenant = Substitute.For<ISiteRegistry>();
        noTenant.FindHostname("a.test").Returns(new SiteHostnameInfo(site, SiteHostnameKind.Both));
        Assert.That(new SiteResolver(noTenant, options, Options.Create(new TenancyOptions { Served = [Guid.NewGuid().ToString()] }))
            .Resolve(new HostString("a.test")).IsRefused, Is.True);
    }

    [Test]
    public void CacheGeneration_IsPerTenant_AndDefaultBucketUnchanged()
    {
        var generation = new CmsCacheGeneration();
        var tenant = Guid.NewGuid();
        var changed = 0;
        generation.Changed += _ => changed++;

        generation.Advance(tenant, 3);
        generation.Advance(tenant, 2);
        generation.AdvanceLocal(tenant);
        generation.AdvanceLocal((Guid?)null);

        Assert.Multiple(() =>
        {
            Assert.That(generation.Current, Is.Zero);
            Assert.That(generation.Key, Is.EqualTo("0.1"));
            Assert.That(generation.CurrentFor(tenant), Is.EqualTo(3));
            Assert.That(generation.KeyFor(tenant), Is.EqualTo("3.1"));
            Assert.That(generation.CurrentFor(null), Is.Zero);
            Assert.That(generation.KeyFor(null), Is.EqualTo("0.1"));
            Assert.That(changed, Is.EqualTo(3));
        });
        var silent = new CmsCacheGeneration();
        var other = Guid.NewGuid();
        silent.Advance(other, 1);
        silent.AdvanceLocal(other);
        Assert.That(silent.KeyFor(other), Is.EqualTo("1.1"));
    }

    [Test]
    public async Task HybridCache_TenantKeyAndTag_UsedOnlyForNonDefaultTenant()
    {
        var generation = new CmsCacheGeneration();
        var site = Guid.NewGuid();
        var tenant = Guid.NewGuid();
        var siteContext = Substitute.For<ISiteContext>();
        siteContext.SiteId.Returns(site);
        var sites = Substitute.For<ISiteRegistry>();
        sites.TenantOfSite(site).Returns(tenant);
        sites.DefaultTenantId.Returns(Guid.NewGuid());
        var services = new ServiceCollection();
        services.AddHybridCache();
        var provider = services.BuildServiceProvider();
        var hybrid = provider.GetRequiredService<HybridCache>();
        var tenantCache = new HybridContentReadCache(hybrid, generation, TimeSpan.FromMinutes(1), siteContext, sites);
        var defaultCache = new HybridContentReadCache(hybrid, generation, TimeSpan.FromMinutes(1),
            Substitute.For<ISiteContext>(), Substitute.For<ISiteRegistry>());
        var noContextCache = new HybridContentReadCache(hybrid, generation, TimeSpan.FromMinutes(1));

        Assert.That(await tenantCache.GetOrCreateAsync("k", _ => ValueTask.FromResult("v")), Is.EqualTo("v"));
        Assert.That(await defaultCache.GetOrCreateAsync("k2", _ => ValueTask.FromResult("v2")), Is.EqualTo("v2"));
        Assert.That(await noContextCache.GetOrCreateAsync("k3", _ => ValueTask.FromResult("v3")), Is.EqualTo("v3"));
        await hybrid.RemoveByTagAsync($"{HybridContentReadCache.Tag}:{tenant}");
        Assert.That(await tenantCache.GetOrCreateAsync("k", _ => ValueTask.FromResult("miss")), Is.EqualTo("miss"));
        sites.TenantOfSite(site).Returns(sites.DefaultTenantId);
        Assert.That(await tenantCache.GetOrCreateAsync("k4", _ => ValueTask.FromResult("default")), Is.EqualTo("default"));
        var onlySite = new HybridContentReadCache(hybrid, generation, TimeSpan.FromMinutes(1), siteContext);
        var onlyRegistry = new HybridContentReadCache(hybrid, generation, TimeSpan.FromMinutes(1), null, sites);
        Assert.That(await onlySite.GetOrCreateAsync("k5", _ => ValueTask.FromResult("v5")), Is.EqualTo("v5"));
        Assert.That(await onlyRegistry.GetOrCreateAsync("k6", _ => ValueTask.FromResult("v6")), Is.EqualTo("v6"));
        provider.Dispose();
    }

    [Test]
    public void CatalogDbContext_ModelCanBeBuilt()
    {
        var options = new DbContextOptionsBuilder<CatalogDbContext>().UseInMemoryDatabase(TestContexts.NewDb()).Options;
        using var context = new CatalogDbContext(options);
        Assert.Multiple(() =>
        {
            Assert.That(context.Tenants, Is.Not.Null);
            Assert.That(context.Sites, Is.Not.Null);
            Assert.That(context.SiteHostnames, Is.Not.Null);
            Assert.That(context.SiteCultures, Is.Not.Null);
            Assert.That(context.SiteSettings, Is.Not.Null);
            Assert.That(context.DataProtectionKeys, Is.Not.Null);
            Assert.That(context.Model.FindEntityType(typeof(SiteDTO)), Is.Not.Null);
        });
    }

    [Test]
    public async Task TenantService_Create_ReportsTheStateProvisioningLeft()
    {
        using var provider = CatalogProvider(TestContexts.NewDb());
        using var scope = provider.CreateScope();
        var provisioner = Substitute.For<ITenantProvisioner>();
        provisioner.ProvisionAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(async call =>
        {
            using var own = provider.CreateScope();
            var catalog = own.ServiceProvider.GetRequiredService<CatalogDbContext>();
            (await catalog.Tenants.SingleAsync(t => t.Id == call.Arg<Guid>())).State = TenantState.Unavailable;
            await catalog.SaveChangesAsync();
            return false;
        });

        var created = await new TenantService(scope.ServiceProvider.GetRequiredService<CatalogDbContext>(), provisioner).CreateAsync("Down", "Host=down");

        Assert.That(created.State, Is.EqualTo(TenantState.Unavailable));
    }

    [Test]
    public void IsTenantActive_OnlyAnInactiveTenantsSiteIsNot()
    {
        var (active, inactive, unowned, main) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var tenant = Guid.NewGuid();
        var sites = Substitute.For<ISiteRegistry>();
        sites.TenantIds.Returns([tenant]);
        sites.TenantOfSite(active).Returns(tenant);
        sites.TenantOfSite(inactive).Returns(Guid.NewGuid());
        sites.TenantOfSite(main).Returns(TenantDefaults.DefaultTenantId);

        Assert.That(new[] { active, inactive, unowned, main }.Select(sites.IsTenantActive), Is.EqualTo(new[] { true, false, true, true }));
        Assert.That(() => SiteRegistryExtensions.IsTenantActive(null!, main), Throws.ArgumentNullException);
    }

    [Test]
    public async Task TenantWithoutADatabase_NeverUsesTheMainOne()
    {
        using var provider = CatalogProvider(TestContexts.NewDb());
        using var scope = provider.CreateScope();
        var catalog = scope.ServiceProvider.GetRequiredService<CatalogDbContext>();
        var provisioner = Substitute.For<ITenantProvisioner>();
        var service = new TenantService(catalog, provisioner);
        var declared = Guid.NewGuid();

        var created = await service.CreateAsync("NoDb", " ");
        await service.EnsureAsync(declared, "Declared", null);
        var activated = await service.SetStateAsync(created.Id, TenantState.Active);

        var main = Substitute.For<ITenantConnectionResolver>();
        main.MainConnectionString.Returns("Host=main");
        Assert.Multiple(async () =>
        {
            Assert.That(created.State, Is.EqualTo(TenantState.Unavailable));
            Assert.That((await service.GetAsync(declared))!.State, Is.EqualTo(TenantState.Unavailable));
            Assert.That(activated.ErrorMessage, Is.EqualTo(TenantService.ConnectionRequiredMessage));
            Assert.That(() => new ScopedTenantConnectionResolver(catalog, main).Resolve(created.Id), Throws.InvalidOperationException);
            Assert.That(async () => await new TenantConnectionResolver(provider.GetRequiredService<IServiceScopeFactory>(), provider).ResolveAsync(created.Id),
                Throws.InvalidOperationException);
        });
        await provisioner.DidNotReceiveWithAnyArgs().ProvisionAsync(default, default);
    }

    private static async Task<(CatalogDbContext Catalog, ITenantProvisioner Provisioner, ITenantConnectionResolver Connections, TenantDTO Tenant)> TenantAsync(TenantState state)
    {
        var catalog = new CatalogDbContext(new DbContextOptionsBuilder<CatalogDbContext>().UseInMemoryDatabase(TestContexts.NewDb()).Options);
        var tenant = new TenantDTO { Id = Guid.NewGuid(), Name = "T", ConnectionString = "Host=old", State = state };
        catalog.Tenants.Add(tenant);
        await catalog.SaveChangesAsync();
        return (catalog, Substitute.For<ITenantProvisioner>(), Substitute.For<ITenantConnectionResolver>(), tenant);
    }

    [TestCase(TenantState.Active, 1)]
    [TestCase(TenantState.Unavailable, 1)]
    [TestCase(TenantState.Disabled, 0)]
    public async Task UpdateAsync_AnotherDatabase_IsProvisionedUnlessDisabled(TenantState state, int provisioned)
    {
        var (catalog, provisioner, connections, tenant) = await TenantAsync(state);
        var service = new TenantService(catalog, provisioner, null, connections);

        await service.UpdateAsync(tenant with { Name = "Renamed" });
        await provisioner.DidNotReceiveWithAnyArgs().ProvisionAsync(default, default);
        await service.UpdateAsync(tenant with { ConnectionString = "Host=new" });

        connections.Received(1).Invalidate(tenant.Id);
        await provisioner.Received(provisioned).ProvisionAsync(tenant.Id, Arg.Any<CancellationToken>());
        Assert.That((await service.GetAsync(tenant.Id))!.ConnectionString, Is.EqualTo("Host=new"));
        catalog.Dispose();
    }

    [TestCase(TenantState.Disabled, 1)]
    [TestCase(TenantState.Unavailable, 0)]
    public async Task SetStateAsync_Disabled_IsWrittenToTheTenantsDatabase(TenantState state, int marked)
    {
        var (catalog, provisioner, _, tenant) = await TenantAsync(TenantState.Active);
        var mirror = Substitute.For<ITenantMirror>();

        await new TenantService(catalog, provisioner, mirror: mirror).SetStateAsync(tenant.Id, state);

        await mirror.Received(marked).TryMarkDisabledAsync(tenant.Id, Arg.Any<CancellationToken>());
        catalog.Dispose();
    }

    [Test]
    public async Task ANewTenant_IsProvisioning_UntilTheProvisionerSaysOtherwise()
    {
        var (catalog, provisioner, _, _) = await TenantAsync(TenantState.Active);
        var service = new TenantService(catalog, provisioner);
        var declared = Guid.NewGuid();

        var created = await service.CreateAsync("New", "Host=new");
        await service.EnsureAsync(declared, "Declared", "Host=declared");

        Assert.Multiple(async () =>
        {
            Assert.That(created.State, Is.EqualTo(TenantState.Provisioning));
            Assert.That((await service.GetAsync(declared))!.State, Is.EqualTo(TenantState.Provisioning));
            Assert.That((await service.SetStateAsync(created.Id, TenantState.Provisioning)).Success, Is.False);
        });
        catalog.Dispose();
    }

    [Test]
    public async Task ARefusedSecret_IsNeverStored()
    {
        var (catalog, provisioner, _, tenant) = await TenantAsync(TenantState.Active);
        var policy = Substitute.For<ITenantSecretPolicy>();
        policy.When(p => p.ThrowIfRefused()).Do(_ => throw new InvalidOperationException("no certificate"));
        var service = new TenantService(catalog, provisioner, secrets: policy);

        Assert.Multiple(() =>
        {
            Assert.That(() => service.CreateAsync("New", "Host=new"), Throws.InvalidOperationException);
            Assert.That(() => service.EnsureAsync(Guid.NewGuid(), "Declared", "Host=declared"), Throws.InvalidOperationException);
            Assert.That(() => service.UpdateAsync(tenant with { ConnectionString = "Host=new" }), Throws.InvalidOperationException);
        });
        Assert.That((await service.UpdateAsync(tenant with { Name = "Renamed" })).Success, Is.True);
        Assert.That(await catalog.Tenants.AsNoTracking().Select(t => t.ConnectionString).ToListAsync(), Is.EqualTo(new[] { "Host=old" }));
        catalog.Dispose();
    }

    [Test]
    public async Task ConnectionResolver_Invalidated_ReadsTheConnectionAgain()
    {
        var (db, id) = (TestContexts.NewDb(), Guid.NewGuid());
        using var provider = CatalogProvider(db);
        async Task ConnectAsync(string connection)
        {
            using var scope = provider.CreateScope();
            var catalog = scope.ServiceProvider.GetRequiredService<CatalogDbContext>();
            var tenant = await catalog.Tenants.FirstOrDefaultAsync(t => t.Id == id) ?? catalog.Tenants.Add(new TenantDTO { Id = id, Name = "T" }).Entity;
            tenant.ConnectionString = connection;
            await catalog.SaveChangesAsync();
        }
        var resolver = new TenantConnectionResolver(provider.GetRequiredService<IServiceScopeFactory>(), provider);
        await ConnectAsync("Host=1");
        await resolver.ResolveAsync(id);

        await ConnectAsync("Host=2");
        var cached = await resolver.ResolveAsync(id);
        resolver.Invalidate();

        Assert.That((cached, await resolver.ResolveAsync(id)), Is.EqualTo(("Host=1", "Host=2")));
    }

    [Test]
    public void ServedSites_AreThoseOfActiveTenants_ThatTheHostNames()
    {
        var (tenant, disabled) = (Guid.NewGuid(), Guid.NewGuid());
        var (main, one, two, off, orphan) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var sites = Substitute.For<ISiteRegistry>();
        sites.SiteIds.Returns([main, one, two, off, orphan]);
        sites.TenantIds.Returns([TenantDefaults.DefaultTenantId, tenant]);
        sites.TenantOfSite(main).Returns(TenantDefaults.DefaultTenantId);
        sites.TenantOfSite(one).Returns(tenant);
        sites.TenantOfSite(two).Returns(tenant);
        sites.TenantOfSite(off).Returns(disabled);

        Assert.Multiple(() =>
        {
            Assert.That(sites.ServedSites(new TenancyOptions()), Is.EqualTo(new[] { main, one, two, orphan }));
            Assert.That(sites.ServedSites(new TenancyOptions { Served = [tenant.ToString(), "nonsense"] }), Is.EqualTo(new[] { one, two }));
            Assert.That(sites.ServedSites(new TenancyOptions { Served = [two.ToString(), off.ToString()] }), Is.EqualTo(new[] { two }));
            Assert.That(() => ((ISiteRegistry)null!).ServedSites(new TenancyOptions()), Throws.ArgumentNullException);
            Assert.That(() => sites.ServedSites(null!), Throws.ArgumentNullException);
        });
    }

    [Test]
    public void TenantsToRun_AreTheServedOnes_OrTheDefaultWhileNoneIsKnown()
    {
        var tenant = Guid.NewGuid();
        var known = Substitute.For<ISiteRegistry>();
        known.TenantIds.Returns([TenantDefaults.DefaultTenantId, tenant]);
        var empty = Substitute.For<ISiteRegistry>();
        empty.TenantIds.Returns([]);

        Assert.Multiple(() =>
        {
            Assert.That(known.TenantsToRun(new TenancyOptions()), Is.EqualTo(new[] { TenantDefaults.DefaultTenantId, tenant }));
            Assert.That(empty.TenantsToRun(new TenancyOptions()), Is.EqualTo(new[] { TenantDefaults.DefaultTenantId }));
            Assert.That(known.TenantsToRun(new TenancyOptions { Served = [Guid.NewGuid().ToString()] }), Is.Empty);
        });
    }

    [Test]
    public void ServedTenants_AreAllUnlessTheHostNamesSome()
    {
        var (a, b, siteOfB) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var sites = Substitute.For<ISiteRegistry>();
        sites.TenantIds.Returns([a, b]);
        sites.SiteIdsOfTenant(a).Returns([]);
        sites.SiteIdsOfTenant(b).Returns([siteOfB]);

        Assert.Multiple(() =>
        {
            Assert.That(sites.ServedTenants(new TenancyOptions()), Is.EqualTo(new[] { a, b }));
            Assert.That(sites.ServedTenants(new TenancyOptions { Served = [a.ToString(), "nonsense"] }), Is.EqualTo(new[] { a }));
            Assert.That(sites.ServedTenants(new TenancyOptions { Served = [siteOfB.ToString()] }), Is.EqualTo(new[] { b }));
            Assert.That(() => ((ISiteRegistry)null!).ServedTenants(new TenancyOptions()), Throws.ArgumentNullException);
            Assert.That(() => sites.ServedTenants(null!), Throws.ArgumentNullException);
        });
    }
}
