using System.Security.Claims;

using ModelContextProtocol;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Data.Services.Tenancy;
using WebWayCMS.Data.Services.Users;

namespace WebWayCMS.Mcp.Tests;

/// <summary>A site Admin reaches the grants of that site; a tenant's and the system's need a system Admin.</summary>
[TestFixture]
public class SiteGrantToolsetTests
{
    private static readonly Guid Site = Guid.NewGuid();
    private static readonly Guid Other = Guid.NewGuid();
    private static readonly Guid Tenant = Guid.NewGuid();

    private ISiteGrantService _grants = null!;
    private ISiteContext _siteContext = null!;
    private ISiteRegistry _sites = null!;
    private ITenantContext _tenant = null!;

    [SetUp]
    public void SetUp()
    {
        _grants = Substitute.For<ISiteGrantService>();
        _grants.IsSiteAdminAsync(Arg.Any<ClaimsPrincipal?>(), Site, Arg.Any<Guid?>(), Arg.Any<CancellationToken>()).Returns(true);
        _grants.SetGrantsAsync(default!, default!, default, default).ReturnsForAnyArgs((true, (string?)null));
        _siteContext = Substitute.For<ISiteContext>();
        _siteContext.SiteId.Returns(Site);
        _sites = Substitute.For<ISiteRegistry>();
        _sites.TenantOfSite(Site).Returns(Tenant);
        _tenant = Substitute.For<ITenantContext>();
        _tenant.TenantId.Returns(Tenant);
    }

    private SiteGrantToolset Tools(params ICatalogGuard[] guards) => new(_grants, _siteContext, _sites, TestCaller.Editor, _tenant, guards);

    [Test]
    public void Constructor_NullArguments_Throw()
        => Assert.Multiple(() =>
        {
            Assert.That(() => new SiteGrantToolset(null!, _siteContext, _sites, TestCaller.Admin, _tenant), Throws.ArgumentNullException);
            Assert.That(() => new SiteGrantToolset(_grants, null!, _sites, TestCaller.Admin, _tenant), Throws.ArgumentNullException);
            Assert.That(() => new SiteGrantToolset(_grants, _siteContext, null!, TestCaller.Admin, _tenant), Throws.ArgumentNullException);
            Assert.That(() => new SiteGrantToolset(_grants, _siteContext, _sites, null!, _tenant), Throws.ArgumentNullException);
            Assert.That(() => new SiteGrantToolset(_grants, _siteContext, _sites, TestCaller.Admin, null!), Throws.ArgumentNullException);
        });

    [Test]
    public async Task ListSiteGrants_OfTheCallersSiteOnly()
    {
        var grant = new SiteGrantDTO();
        _grants.ListForSiteAsync(Site, Tenant, Arg.Any<CancellationToken>()).Returns([grant]);

        Assert.That(await Tools().ListSiteGrants(), Is.EqualTo(new[] { grant }));
        Assert.That(() => Tools().ListSiteGrants(Other), Throws.InstanceOf<McpException>());
        await _grants.DidNotReceive().ListForSiteAsync(Other, Arg.Any<Guid?>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task SetSiteGrants_ASiteAdmin_ChangesThatSiteOnly()
    {
        Assert.That((await Tools().SetSiteGrants("u", ["Editor"])).Deleted, Is.True);
        await _grants.Received(1).SetGrantsAsync("u", Arg.Is<IReadOnlyCollection<string>>(r => r.Single() == "Editor"), SiteGrantScope.Site, Site, Arg.Any<CancellationToken>());
        _grants.ClearReceivedCalls();

        Assert.Multiple(() =>
        {
            Assert.That(() => Tools().SetSiteGrants("u", ["Admin"], scopeId: Other), Throws.InstanceOf<McpException>());
            Assert.That(() => Tools().SetSiteGrants("u", ["Admin"], "Tenant"), Throws.InstanceOf<McpException>());
            Assert.That(() => Tools().SetSiteGrants("u", ["Admin"], "System"), Throws.InstanceOf<McpException>());
            Assert.That(() => Tools().SetSiteGrants("u", ["Admin"], "Galaxy"), Throws.InstanceOf<McpException>());
        });
        await _grants.DidNotReceiveWithAnyArgs().SetGrantsAsync(default!, default!, default, default);
    }

    [Test]
    public async Task SetSiteGrants_ASystemAdmin_ChangesTheTenantAndTheSystem()
    {
        _grants.IsSystemAdminAsync(Arg.Any<ClaimsPrincipal?>(), Arg.Any<CancellationToken>()).Returns(true);

        await Tools().SetSiteGrants("u", ["Admin"], "Tenant");
        await Tools().SetSiteGrants("u", null!, "System", Other);

        await _grants.Received(1).SetGrantsAsync("u", Arg.Any<IReadOnlyCollection<string>>(), SiteGrantScope.Tenant, Tenant, Arg.Any<CancellationToken>());
        await _grants.Received(1).SetGrantsAsync("u", Arg.Is<IReadOnlyCollection<string>>(r => r.Count == 0), SiteGrantScope.System, null, Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task WithoutASite_OrRefused_Throws()
    {
        var guard = Substitute.For<ICatalogGuard>();
        guard.CheckAsync(null!, null).ReturnsForAnyArgs(CatalogGuardDecision.Deny("No."));
        Assert.That(() => Tools(guard).SetSiteGrants("u", []), Throws.InstanceOf<McpException>().With.Message.EqualTo("No."));
        await _grants.DidNotReceiveWithAnyArgs().SetGrantsAsync(default!, default!, default, default);

        _grants.SetGrantsAsync(default!, default!, default, default).ReturnsForAnyArgs((false, "The last Admin."));
        Assert.That(() => Tools().SetSiteGrants("u", []), Throws.InstanceOf<McpException>().With.Message.EqualTo("The last Admin."));

        _siteContext.SiteId.Returns((Guid?)null);
        Assert.That(() => Tools().SetSiteGrants("u", []), Throws.InstanceOf<McpException>().With.Message.EqualTo("No site is set."));
        Assert.That(() => Tools().ListSiteGrants(), Throws.InstanceOf<McpException>().With.Message.EqualTo("No site is set."));
    }
}
