using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Data.Services.Users;
using WebWayCMS.Mcp;

namespace WebWayCMS.Mcp.Tests;

[TestFixture]
public class SiteToolsetTests
{
    [Test]
    public void Constructor_NullArguments_Throw()
    {
        Assert.Multiple(() =>
        {
            Assert.That(() => new SiteToolset(null!, Substitute.For<ISiteContext>()), Throws.ArgumentNullException);
            Assert.That(() => new SiteToolset(Substitute.For<ISiteService>(), null!), Throws.ArgumentNullException);
        });
    }

    [Test]
    public async Task ListSites_MarksTheCurrentSite()
    {
        var current = Guid.NewGuid();
        var other = Guid.NewGuid();
        var sites = Substitute.For<ISiteService>();
        sites.ListAsync(Arg.Any<CancellationToken>()).Returns(new List<SiteInfo>
        {
            new(current, "Main", true, ["www.example.com"]),
            new(other, "Other", false, []),
        });
        var context = Substitute.For<ISiteContext>();
        context.SiteId.Returns(current);

        var result = await new SiteToolset(sites, context).ListSites();

        Assert.That(result, Is.EqualTo(new[]
        {
            new McpSiteInfo(current, "Main", true, true, ["www.example.com"]),
            new McpSiteInfo(other, "Other", false, false, []),
        }).Using<McpSiteInfo>((x, y) => x.Id == y.Id && x.Name == y.Name && x.IsDefault == y.IsDefault
            && x.IsCurrent == y.IsCurrent && x.Hostnames.SequenceEqual(y.Hostnames)));
    }

    [Test]
    public async Task ListSites_ReportsTheCulturesWithTheirPublicFlag()
    {
        var current = Guid.NewGuid();
        var sites = Substitute.For<ISiteService>();
        sites.ListAsync(Arg.Any<CancellationToken>()).Returns(new List<SiteInfo>
        {
            new(current, "Main", true, [], Cultures: new List<SiteCultureInfo>
            {
                new("en-us", true, 0),
                new("fr", false, 1),
                new("es", false, 2, IsPublic: false)
            }),
        });
        var context = Substitute.For<ISiteContext>();
        context.SiteId.Returns(current);

        var result = await new SiteToolset(sites, context).ListSites();

        Assert.That(result.Single().Cultures, Is.EqualTo(new[]
        {
            new McpSiteCulture("en-us", true, true),
            new McpSiteCulture("fr", false, true),
            new McpSiteCulture("es", false, false),
        }));
    }

    [Test]
    public async Task DeleteSite_PassesOnWhetherItsContentGoesToo()
    {
        var site = Guid.NewGuid();
        var sites = Substitute.For<ISiteService>();
        sites.DeleteAsync(site, false, Arg.Any<CancellationToken>()).Returns((false, "It has content."));
        sites.DeleteAsync(site, true, Arg.Any<CancellationToken>()).Returns((true, (string?)null));
        var grants = Substitute.For<ISiteGrantService>();
        grants.IsSystemAdminAsync(Arg.Any<System.Security.Claims.ClaimsPrincipal>(), Arg.Any<CancellationToken>()).Returns(true);
        var tools = new SiteToolset(sites, Substitute.For<ISiteContext>(), TestCaller.Admin, grants);

        Assert.That(() => tools.DeleteSite(site), Throws.InstanceOf<ModelContextProtocol.McpException>().With.Message.EqualTo("It has content."));
        Assert.That((await tools.DeleteSite(site, deleteContent: true)).Deleted, Is.True);
    }
}
