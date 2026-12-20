using System.Security.Claims;

using ModelContextProtocol;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Settings;
using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Data.Services.Tenancy;
using WebWayCMS.Data.Services.Users;

namespace WebWayCMS.Mcp.Tests;

/// <summary>The catalog tools must not open the admin on a public name, skip a policy guard or trust a site's Admin role.</summary>
[TestFixture]
public class CatalogToolsetSecurityTests
{
    private static readonly Guid Site = Guid.NewGuid();

    private ISiteService _sites = null!;
    private ISiteContext _siteContext = null!;
    private ISiteRegistry _registry = null!;
    private ISiteGrantService _grants = null!;
    private IMcpCaller _caller = null!;
    private SiteDefinition? _declared;

    [SetUp]
    public void SetUp()
    {
        _declared = null;
        _sites = Substitute.For<ISiteService>();
        _sites.GetAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(new SiteInfo(Site, "S", false, ["www.example.com", "admin.example.com"])
        {
            HostnameKinds = new Dictionary<string, SiteHostnameKind>
            {
                ["www.example.com"] = SiteHostnameKind.Public,
                ["admin.example.com"] = SiteHostnameKind.Admin
            }
        });
        _sites.EnsureSitesAsync(Arg.Do<IReadOnlyList<SiteDefinition>>(d => _declared = d.Single()), Arg.Any<CancellationToken>()).Returns(Site);
        _siteContext = Substitute.For<ISiteContext>();
        _siteContext.SiteId.Returns(Site);
        _registry = Substitute.For<ISiteRegistry>();
        _grants = Substitute.For<ISiteGrantService>();
        _grants.IsSystemAdminAsync(Arg.Any<ClaimsPrincipal?>(), Arg.Any<CancellationToken>()).Returns(true);
        _grants.IsSiteAdminAsync(Arg.Any<ClaimsPrincipal?>(), Arg.Any<Guid>(), Arg.Any<Guid?>(), Arg.Any<CancellationToken>()).Returns(true);
        _caller = Substitute.For<IMcpCaller>();
        _caller.User.Returns(new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Role, "Admin")], "test")));
    }

    private SiteToolset Tools(ITenantService? tenants = null) => new(_sites, _siteContext, _caller, _grants, _registry, tenants: tenants);

    [Test]
    public async Task SetSiteHostnames_KeepsWhatANameServes()
    {
        var info = await Tools().SetSiteHostnames(Site, ["www.example.com", "new.example.com"]);

        Assert.Multiple(() =>
        {
            Assert.That(_declared!.HostnameKinds["www.example.com"], Is.EqualTo(SiteHostnameKind.Public));
            Assert.That(_declared.HostnameKinds["new.example.com"], Is.EqualTo(SiteHostnameKind.Public));
            Assert.That(info.HostnameKinds!["www.example.com"], Is.EqualTo("Public"));
        });
    }

    [Test]
    public async Task UpdateSite_CulturesOnly_KeepsTheHostNamesAndTheirKinds()
    {
        await Tools().UpdateSite(Site, cultures: ["en-us"]);

        Assert.Multiple(() =>
        {
            Assert.That(_declared!.Hostnames, Is.EqualTo(new[] { "www.example.com", "admin.example.com" }));
            Assert.That(_declared.HostnameKinds["www.example.com"], Is.EqualTo(SiteHostnameKind.Public));
        });
    }

    [Test]
    public void BadKindsOrTenant_AreRefused()
    {
        var tools = Tools(Substitute.For<ITenantService>());
        Assert.Multiple(() =>
        {
            Assert.That(() => tools.SetSiteHostnames(Site, ["www.example.com"], ["Nope"]), Throws.InstanceOf<McpException>());
            Assert.That(() => tools.UpdateSite(Site, hostnameKinds: ["Both"]), Throws.InstanceOf<McpException>());
            Assert.That(() => tools.CreateSite("X", tenantId: Guid.NewGuid()), Throws.InstanceOf<McpException>());
        });
    }

    [Test]
    public async Task SetSiteSetting_RefusedByAGuard_StoresNothing()
    {
        var settings = Substitute.For<ISiteSettings>();
        var guard = Substitute.For<ICatalogGuard>();
        guard.CheckAsync(Arg.Any<CatalogOperation>(), Arg.Any<ClaimsPrincipal?>(), Arg.Any<CancellationToken>()).Returns(new CatalogGuardDecision(false, "No."));
        var tools = new SiteSettingsToolset(settings, _siteContext, _registry, _caller, Substitute.For<ITenantContext>(), _grants, [guard]);

        Assert.That(() => tools.SetSiteSetting("Smtp:Host", "x"), Throws.InstanceOf<McpException>());

        await settings.DidNotReceiveWithAnyArgs().SetAsync(default, default, default!, default!, default, default);
    }

    [Test]
    public async Task SetSiteSetting_WhereAccountEmailsGo_NeedsASystemAdmin()
    {
        _grants.IsSystemAdminAsync(Arg.Any<ClaimsPrincipal?>(), Arg.Any<CancellationToken>()).Returns(false);
        var settings = Substitute.For<ISiteSettings>();
        settings.SetAsync(default, default, default!, default!, default, default).ReturnsForAnyArgs((true, (string?)null));
        var tools = new SiteSettingsToolset(settings, _siteContext, _registry, _caller, Substitute.For<ITenantContext>(), _grants);

        Assert.That(() => tools.SetSiteSetting("smtp:Host", "x"), Throws.InstanceOf<McpException>());
        Assert.That(() => tools.SetSiteSetting("PublicUrl:BaseUrl", "https://evil.example"), Throws.InstanceOf<McpException>());
        await settings.DidNotReceiveWithAnyArgs().SetAsync(default, default, default!, default!, default, default);

        await tools.SetSiteSetting("Robots:ExtraDisallow", "/x");
        await settings.Received(1).SetAsync(SiteSettingScope.Site, Site, "Robots:ExtraDisallow", "/x", false, Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task CreateTenant_WithoutAConnectionString_IsRefused()
    {
        var tenants = Substitute.For<ITenantService>();

        Assert.That(() => new TenantToolset(tenants, _caller, _grants).CreateTenant("T", " "), Throws.InstanceOf<McpException>());

        await tenants.DidNotReceiveWithAnyArgs().CreateAsync(default!, default, default);
    }

    [Test]
    public void WithoutAGrantService_ASitesAdminRoleIsNoSystemAdmin()
        => Assert.That(() => new TenantToolset(Substitute.For<ITenantService>(), _caller).ListTenants(), Throws.InstanceOf<McpException>());
}
