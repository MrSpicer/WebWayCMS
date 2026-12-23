using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Data.Services.Themes;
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

    [Test]
    public async Task ListThemes_ReportsSupportedSidesAndUsedSites()
    {
        var site = Guid.NewGuid();
        var sites = Substitute.For<ISiteService>();
        sites.ListAsync(Arg.Any<CancellationToken>()).Returns(new List<SiteInfo>
        {
            new(site, "Main", true, []) { PublicTheme = "Worked", AdminTheme = "AdminOnly" }
        });
        var themes = new ThemeCatalog(
        [
            new(new ThemeManifest { Name = "Worked", Title = "Worked Theme", Supports = ["public", "admin"] }, "Worked"),
            new(new ThemeManifest { Name = "AdminOnly", Title = "Admin", Supports = ["admin"] }, "Admin"),
        ]);
        var context = Substitute.For<ISiteContext>();
        context.SiteId.Returns(site);

        var result = await new SiteToolset(sites, context, themes: themes).ListThemes();

        var worked = result.Single(t => t.Name == "Worked");
        Assert.Multiple(() =>
        {
            Assert.That(worked.Title, Is.EqualTo("Worked Theme"));
            Assert.That(worked.Supports, Is.EqualTo(new[] { "public", "admin" }));
            Assert.That(worked.Sites.Single(), Is.EqualTo(new McpThemeSite(site, "Main", true, false)));
            Assert.That(result.Single(t => t.Name == "AdminOnly").Sites.Single().Admin, Is.True);
        });
    }

    [Test]
    public async Task SetSiteThemes_KeepsOmittedValuesAndClearsWithEmptyString()
    {
        var site = Guid.NewGuid();
        var sites = Substitute.For<ISiteService>();
        sites.GetAsync(site, Arg.Any<CancellationToken>()).Returns(
            new SiteInfo(site, "Main", true, []) { PublicTheme = "Worked", AdminTheme = "AdminOnly" });
        sites.SetThemesAsync(Arg.Any<Guid>(), Arg.Any<string?>(), Arg.Any<string?>(), Arg.Any<CancellationToken>()).Returns((true, (string?)null));
        var grants = Substitute.For<ISiteGrantService>();
        grants.IsSystemAdminAsync(Arg.Any<System.Security.Claims.ClaimsPrincipal>(), Arg.Any<CancellationToken>()).Returns(true);
        var tools = new SiteToolset(sites, Substitute.For<ISiteContext>(), TestCaller.Admin, grants);

        await tools.SetSiteThemes(site, publicTheme: "");
        await sites.Received(1).SetThemesAsync(site, "", "AdminOnly", Arg.Any<CancellationToken>());
        Assert.That(await tools.SetSiteThemes(site), Is.Not.Null);
        await sites.Received().SetThemesAsync(site, "Worked", "AdminOnly", Arg.Any<CancellationToken>());
    }

    [Test]
    public void SetSiteThemes_RequiresSystemAdmin()
    {
        var tools = new SiteToolset(Substitute.For<ISiteService>(), Substitute.For<ISiteContext>());
        Assert.That(() => tools.SetSiteThemes(Guid.NewGuid(), "Worked"), Throws.InstanceOf<ModelContextProtocol.McpException>());
    }

}
