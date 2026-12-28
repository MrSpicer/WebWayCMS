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

[TestFixture]
public class SiteSettingsToolsetTests
{
    private static readonly Guid Site = Guid.NewGuid();
    private static readonly Guid Tenant = Guid.NewGuid();

    private ISiteSettings _settings = null!;
    private ISiteContext _siteContext = null!;
    private ISiteRegistry _sites = null!;
    private ITenantContext _tenant = null!;
    private ISiteGrantService _grants = null!;

    [SetUp]
    public void SetUp()
    {
        _settings = Substitute.For<ISiteSettings>();
        _settings.SetAsync(default, default, default!, default!, default).ReturnsForAnyArgs((true, (string?)null));
        _siteContext = Substitute.For<ISiteContext>();
        _siteContext.SiteId.Returns(Site);
        _sites = Substitute.For<ISiteRegistry>();
        _sites.TenantOfSite(Site).Returns(Tenant);
        _tenant = Substitute.For<ITenantContext>();
        _tenant.TenantId.Returns(Tenant);
        _grants = Substitute.For<ISiteGrantService>();
        _grants.IsSiteAdminAsync(Arg.Any<ClaimsPrincipal?>(), Site, Tenant, Arg.Any<CancellationToken>()).Returns(true);
    }

    private SiteSettingsToolset Tools() => new(_settings, _siteContext, _sites, TestCaller.Editor, _tenant, _grants);

    [Test]
    public void Constructor_NullArguments_Throw()
        => Assert.Multiple(() =>
        {
            Assert.That(() => new SiteSettingsToolset(null!, _siteContext, _sites, TestCaller.Admin, _tenant), Throws.ArgumentNullException);
            Assert.That(() => new SiteSettingsToolset(_settings, null!, _sites, TestCaller.Admin, _tenant), Throws.ArgumentNullException);
            Assert.That(() => new SiteSettingsToolset(_settings, _siteContext, null!, TestCaller.Admin, _tenant), Throws.ArgumentNullException);
            Assert.That(() => new SiteSettingsToolset(_settings, _siteContext, _sites, null!, _tenant), Throws.ArgumentNullException);
            Assert.That(() => new SiteSettingsToolset(_settings, _siteContext, _sites, TestCaller.Admin, null!), Throws.ArgumentNullException);
        });

    [Test]
    public async Task ASiteAdmin_ReachesThatSiteOnly()
    {
        var view = new SiteSettingView("Smtp:Password", null, true, true);
        _settings.ListAsync(SiteSettingScope.Site, Site, Arg.Any<CancellationToken>()).Returns([view]);

        Assert.That(await Tools().GetSiteSettings(), Is.EqualTo(new[] { view }));
        Assert.Multiple(() =>
        {
            Assert.That(() => Tools().GetSiteSettings(scopeId: Guid.NewGuid()), Throws.InstanceOf<McpException>());
            Assert.That(() => Tools().GetSiteSettings("Tenant"), Throws.InstanceOf<McpException>());
            Assert.That(() => Tools().SetSiteSetting("Robots:ExtraDisallow", "/x", scope: "Tenant"), Throws.InstanceOf<McpException>());
            Assert.That(() => Tools().GetSiteSettings("Galaxy"), Throws.InstanceOf<McpException>().With.Message.Contains("Unknown setting scope"));
        });
        await _settings.DidNotReceiveWithAnyArgs().SetAsync(default, default, default!, default!, default);
    }

    [Test]
    public async Task ASystemAdmin_SetsATenantsSetting()
    {
        _grants.IsSystemAdminAsync(Arg.Any<ClaimsPrincipal?>(), Arg.Any<CancellationToken>()).Returns(true);

        await Tools().SetSiteSetting("Smtp:Host", "mail", scope: "Tenant");

        await _settings.Received(1).SetAsync(SiteSettingScope.Tenant, Tenant, "Smtp:Host", "mail", false, Arg.Any<CancellationToken>());
    }

    [Test]
    public void WithoutASite_OrRefused_Throws()
    {
        _settings.SetAsync(default, default, default!, default!, default).ReturnsForAnyArgs((false, "Unknown key."));
        Assert.That(() => Tools().SetSiteSetting("Robots:ExtraDisallow", "/x"), Throws.InstanceOf<McpException>().With.Message.EqualTo("Unknown key."));

        _siteContext.SiteId.Returns((Guid?)null);
        Assert.That(() => Tools().GetSiteSettings(), Throws.InstanceOf<McpException>().With.Message.EqualTo("No site is set."));
    }
}
