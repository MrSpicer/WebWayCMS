using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Settings;
using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Data.Services.Tenancy;

namespace WebWayCMS.Data.Tests;

[TestFixture]
public class SiteSettingsTests
{
    private sealed class SampleOptions
    {
        public string? Host { get; set; }
        public int Port { get; set; }
    }

    private string _db = null!;
    private CatalogDbContext _catalog = null!;
    private readonly Guid _tenant = Guid.NewGuid();
    private readonly Guid _site = Guid.NewGuid();
    private ITenantContext _tenantContext = null!;
    private ISiteContext _siteContext = null!;

    [SetUp]
    public void SetUp()
    {
        _db = TestContexts.NewDb();
        _catalog = CatalogFor(_db);
        _tenantContext = Substitute.For<ITenantContext>();
        _tenantContext.TenantId.Returns(_tenant);
        _siteContext = Substitute.For<ISiteContext>();
        _siteContext.SiteId.Returns(_site);
    }

    [TearDown]
    public void TearDown() => _catalog.Dispose();

    private static CatalogDbContext CatalogFor(string db)
        => new(new DbContextOptionsBuilder<CatalogDbContext>().UseInMemoryDatabase(db).Options);

    private static IConfiguration Config(params (string Key, string? Value)[] values)
        => new ConfigurationBuilder().AddInMemoryCollection(values.Select(v => new KeyValuePair<string, string?>(v.Key, v.Value))).Build();

    private SiteSettings Settings(IConfiguration? config = null, IDataProtectionProvider? dp = null)
        => new(_catalog, config, _tenantContext, _siteContext, dp ?? new EphemeralDataProtectionProvider());

    [Test]
    public void Keys_AllowListPrefixesRegistrationAndSecrets()
    {
        Assert.Multiple(() =>
        {
            Assert.That(SiteSettingKeys.IsAllowed("Smtp:Host"), Is.True);
            Assert.That(SiteSettingKeys.IsAllowed("Csp:Directives:script-src"), Is.True);
            Assert.That(SiteSettingKeys.IsAllowed("Unknown:Key"), Is.False);
            Assert.That(SiteSettingKeys.IsAllowed(null), Is.False);
            Assert.That(SiteSettingKeys.IsSecretKey("Smtp:Password"), Is.True);
            Assert.That(SiteSettingKeys.KnownKeys, Does.Contain("Smtp:Host"));
        });
        SiteSettingKeys.Register("Custom:Allowed");
        Assert.That(SiteSettingKeys.IsAllowed("Custom:Allowed"), Is.True);
        Assert.That(() => SiteSettingKeys.Register(" "), Throws.ArgumentException);
    }

    [Test]
    public async Task Get_LayersHostTenantAndSite_AndCaches()
    {
        var config = Config(("Smtp:Host", "host"), ("Smtp:Port", "25"));
        var settings = Settings(config);
        Assert.That(Settings(config).Get("Smtp:Host"), Is.EqualTo("host"));

        await settings.SetAsync(SiteSettingScope.Tenant, _tenant, "Smtp:Host", "tenant-host", false);
        Assert.That(settings.Get("Smtp:Host"), Is.EqualTo("tenant-host"));
        Assert.That(settings.Get("Smtp:Host"), Is.EqualTo("tenant-host"), "cached");

        await settings.SetAsync(SiteSettingScope.Site, _site, "Smtp:Host", "site-host", false);
        Assert.That(Settings(config).Get("Smtp:Host"), Is.EqualTo("site-host"));
        Assert.That(Settings(config).Get("Smtp:Port"), Is.EqualTo("25"));

        await settings.SetAsync(SiteSettingScope.Site, Guid.NewGuid(), "Smtp:Host", "other", false);
        Assert.That(Settings(config).Get("Smtp:Host"), Is.EqualTo("site-host"));
        Assert.That(() => settings.Get(" "), Throws.ArgumentException);
    }

    [Test]
    public async Task Secrets_AreProtectedAndUnprotected_AndNeverReturnedByList()
    {
        var settings = Settings(Config());
        var saved = await settings.SetAsync(SiteSettingScope.Site, _site, "Smtp:Password", "top-secret", true);
        var row = await _catalog.Set<SiteSettingDTO>().AsNoTracking().SingleAsync();
        Assert.Multiple(() =>
        {
            Assert.That(saved.Success, Is.True);
            Assert.That(row.IsSecret, Is.True);
            Assert.That(row.Value, Does.Not.Contain("top-secret"));
            Assert.That(settings.Get("Smtp:Password"), Is.EqualTo("top-secret"));
        });
        var list = await settings.ListAsync(SiteSettingScope.Site, _site);
        var secretView = list.Single(v => v.Key == "Smtp:Password");
        Assert.Multiple(() =>
        {
            Assert.That(secretView.Value, Is.Null);
            Assert.That(secretView.IsSet, Is.True);
            Assert.That(secretView.IsSecret, Is.True);
            Assert.That(list.Single(v => v.Key == "Smtp:Host").IsSet, Is.False);
        });

        // A corrupted protected value reads as null.
        row.Value = "not-protected";
        await _catalog.SaveChangesAsync();
        Assert.That(Settings(Config()).Get("Smtp:Password"), Is.Null);
    }

    [Test]
    public async Task Set_RefusesUnknownOrSecretWithoutDataProtection_AndAllowsUpdates()
    {
        var settings = new SiteSettings(_catalog, Config(), _tenantContext, _siteContext, null);
        Assert.Multiple(async () =>
        {
            Assert.That((await settings.SetAsync(SiteSettingScope.Site, _site, "Nope:Key", "v", false)).ErrorMessage,
                Is.EqualTo(SiteSettings.KeyNotAllowedMessage));
            Assert.That((await settings.SetAsync(SiteSettingScope.Site, _site, "Smtp:Password", "v", true)).Success, Is.False);
        });
        var first = await settings.SetAsync(SiteSettingScope.Site, _site, "Smtp:Host", null!, false);
        var second = await settings.SetAsync(SiteSettingScope.Site, _site, "Smtp:Host", "updated", false);
        Assert.Multiple(async () =>
        {
            Assert.That(first.Success, Is.True);
            Assert.That(second.Success, Is.True);
            Assert.That(await _catalog.Set<SiteSettingDTO>().CountAsync(), Is.EqualTo(1));
            Assert.That(Settings(Config(), null!).Get("Smtp:Host"), Is.EqualTo("updated"));
        });
    }

    [Test]
    public async Task Bind_LayersOptionsAndIsCached()
    {
        var config = Config(("Smtp:Host", "host"), ("Smtp:Port", "25"), ("Other:Thing", "x"), ("Empty:Value", null));
        var settings = Settings(config);
        await settings.SetAsync(SiteSettingScope.Tenant, _tenant, "Smtp:Port", "30", false);
        await settings.SetAsync(SiteSettingScope.Site, _site, "Smtp:Host", "site", false);

        var bound = settings.Bind<SampleOptions>("Smtp");
        var again = settings.Bind<SampleOptions>("Smtp");

        Assert.Multiple(() =>
        {
            Assert.That(bound.Host, Is.EqualTo("site"));
            Assert.That(bound.Port, Is.EqualTo(30));
            Assert.That(again, Is.SameAs(bound));
            Assert.That(settings.Bind<SampleOptions>("Missing").Host, Is.Null);
            Assert.That(() => settings.Bind<SampleOptions>(" "), Throws.ArgumentException);
        });
    }

    [Test]
    public async Task Bind_WithoutConfigurationOrData_UsesDefaults()
    {
        var settings = new SiteSettings(null);
        Assert.That(settings.Bind<SampleOptions>("Smtp").Host, Is.Null);
        Assert.That(settings.Get("Smtp:Host"), Is.Null);
        Assert.That(await settings.ListAsync(SiteSettingScope.Site, _site), Is.Not.Empty);
        _catalog.Set<SiteSettingDTO>().Add(new SiteSettingDTO { Id = Guid.NewGuid(), Scope = SiteSettingScope.Site, ScopeId = _site, Key = "Smtp:Password", Value = "protected", IsSecret = true });
        _catalog.SaveChanges();
        Assert.That(new SiteSettings(_catalog, null, _tenantContext, _siteContext).Get("Smtp:Password"), Is.Null, "no protector");
        Assert.That(() => settings.SetAsync(SiteSettingScope.Site, _site, "Smtp:Host", "v", false),
            Throws.InvalidOperationException);
    }

    [Test]
    public void SiteContextErrorsAndNoTenant_FallBackToDefaults()
    {
        _siteContext.SiteId.Returns(_ => throw new InvalidOperationException("no request"));
        var settings = new SiteSettings(_catalog, Config(("Smtp:Host", "host")), null, _siteContext);
        Assert.That(settings.Get("Smtp:Host"), Is.EqualTo("host"));
    }

    [Test]
    public void Rows_QueryFailure_ThrowsSiteSettingsUnavailable()
    {
        var disposed = CatalogFor(TestContexts.NewDb());
        disposed.Dispose();
        var settings = new SiteSettings(disposed, Config(("Smtp:Host", "host")), _tenantContext, null);
        // Never the host's value: it could send one site's mail through another's account.
        Assert.That(() => settings.Get("Smtp:Host"), Throws.InstanceOf<SiteSettingsUnavailableException>());
    }

    [Test]
    public void SiteOptions_AndRegistrationExtensions_Work()
    {
        var settings = Settings(Config(("Smtp:Host", "host")));
        Assert.Multiple(() =>
        {
            Assert.That(() => new SiteOptions<SampleOptions>(null!, "Smtp"), Throws.ArgumentNullException);
            Assert.That(() => new SiteOptions<SampleOptions>(settings, " "), Throws.ArgumentException);
            Assert.That(new SiteOptions<SampleOptions>(settings, "Smtp").Value.Host, Is.EqualTo("host"));
        });

        var db = _db;
        var services = new ServiceCollection();
        services.AddSingleton<DbContext>(CatalogFor(db));
        services.AddSiteSettings();
        services.AddSiteOptions<SampleOptions>("Smtp");
        services.AddSiteSettingKey("Test:Key");
        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();
        Assert.That(scope.ServiceProvider.GetRequiredService<ISiteSettings>(), Is.Not.Null);
        Assert.That(scope.ServiceProvider.GetRequiredService<ISiteOptions<SampleOptions>>(), Is.Not.Null);
    }

    [Test]
    public async Task Set_AKeyThatIsAlwaysSecret_IsProtectedWithoutBeingAsked()
    {
        var keys = new EphemeralDataProtectionProvider();
        var saved = await Settings(Config(), keys).SetAsync(SiteSettingScope.Site, _site, "Smtp:Password", "hunter2", isSecret: false);
        var unprotected = await new SiteSettings(_catalog, Config(), _tenantContext, _siteContext, null)
            .SetAsync(SiteSettingScope.Site, _site, "Smtp:Password", "hunter2", isSecret: false);

        var row = await _catalog.Set<SiteSettingDTO>().SingleAsync();
        Assert.Multiple(() =>
        {
            Assert.That(saved.Success, Is.True);
            Assert.That(unprotected.Success, Is.False, "never stored in plain text");
            Assert.That(row.IsSecret, Is.True);
            Assert.That(row.Value, Does.Not.Contain("hunter2"));
            Assert.That(Settings(Config(), keys).Get("Smtp:Password"), Is.EqualTo("hunter2"));
        });
    }

    [TestCase("smtp:Host", true)]
    [TestCase(" PublicUrl:BaseUrl", true)]
    [TestCase("Robots:ExtraDisallow", false)]
    [TestCase(null, false)]
    public void RequiresSystemAdmin_KeysThatRouteAccountEmails(string? key, bool required)
        => Assert.That(SiteSettingKeys.RequiresSystemAdmin(key), Is.EqualTo(required));

    [Test]
    public async Task Get_ASitesValueWins_WhicheverWasStoredFirst()
    {
        await Settings(Config()).SetAsync(SiteSettingScope.Site, _site, "Identity:AllowRegistration", "false", false);
        await Settings(Config()).SetAsync(SiteSettingScope.Tenant, _tenant, "Identity:AllowRegistration", "true", false);

        Assert.That(Settings(Config()).Get("Identity:AllowRegistration"), Is.EqualTo("false"));
    }
}
