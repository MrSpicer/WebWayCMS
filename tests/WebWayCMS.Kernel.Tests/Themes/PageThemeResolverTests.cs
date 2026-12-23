using Microsoft.Extensions.Options;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Data.Services.Themes;
using WebWayCMS.Services.Themes;
using WebWayCMS.Startup;

namespace WebWayCMS.Kernel.Tests.Themes;

[TestFixture]
public class PageThemeResolverTests
{
    private static readonly Guid Site = Guid.NewGuid();
    private static readonly Guid Page = Guid.NewGuid();
    private readonly ISiteContext _siteContext = Substitute.For<ISiteContext>();
    private readonly ISiteRegistry _registry = Substitute.For<ISiteRegistry>();
    private readonly ICMSRouteService _routes = Substitute.For<ICMSRouteService>();

    [SetUp]
    public void SetUp()
    {
        _siteContext.SiteId.Returns(Site);
        _registry.ThemesOf(Arg.Any<Guid?>()).Returns(new SiteThemes("Pub", "Adm"));
        _routes.GetByOwningContentAsync(Page, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<List<CMSRouteDTO>?>(null));
    }

    private PageThemeResolver Resolver(IThemeCatalog? catalog = null, string? ignore = null, bool noSite = false, SiteThemes? themes = null)
    {
        _siteContext.SiteId.Returns(noSite ? (Guid?)null : Site);
        if (themes != null)
            _registry.ThemesOf(Arg.Any<Guid?>()).Returns(themes);
        return new PageThemeResolver(_siteContext, _registry,
            catalog ?? new ThemeCatalog([Theme("Pub", "public", "admin"), Theme("Adm", "public", "admin")]),
            _routes, Options.Create(new ThemesOptions { Ignore = ignore }));
    }

    private static InstalledTheme Theme(string name, params string[] supports)
        => new(new ThemeManifest { Name = name, Supports = supports.ToList() }, name);

    [Test]
    public void Constructor_NullArguments_Throw()
    {
        var catalog = new ThemeCatalog([]);
        var options = Options.Create(new ThemesOptions());
        Assert.Multiple(() =>
        {
            Assert.That(() => new PageThemeResolver(null!, _registry, catalog, _routes, options), Throws.ArgumentNullException);
            Assert.That(() => new PageThemeResolver(_siteContext, null!, catalog, _routes, options), Throws.ArgumentNullException);
            Assert.That(() => new PageThemeResolver(_siteContext, _registry, null!, _routes, options), Throws.ArgumentNullException);
            Assert.That(() => new PageThemeResolver(_siteContext, _registry, catalog, null!, options), Throws.ArgumentNullException);
            Assert.That(() => new PageThemeResolver(_siteContext, _registry, catalog, _routes, null!), Throws.ArgumentNullException);
        });
    }

    [Test]
    public async Task ResolvePageThemeAsync_ChoosesPublicAdminOrLayoutPublic()
    {
        _routes.GetByOwningContentAsync(Page, Arg.Any<CancellationToken>()).Returns((List<CMSRouteDTO>?)null);
        var resolver = Resolver();

        Assert.That(await resolver.ResolvePageThemeAsync(Page), Is.EqualTo("Pub"));

        _routes.GetByOwningContentAsync(Page, Arg.Any<CancellationToken>())
            .Returns([new CMSRouteDTO { Pattern = "/about" }]);
        Assert.That(await resolver.ResolvePageThemeAsync(Page), Is.EqualTo("Pub"));

        _routes.GetByOwningContentAsync(Page, Arg.Any<CancellationToken>())
            .Returns([new CMSRouteDTO { Pattern = "/wadmin/pages" }]);
        Assert.That(await resolver.ResolvePageThemeAsync(Page), Is.EqualTo("Adm"));
        Assert.That(await resolver.ResolvePageThemeAsync(Page, isLayout: true), Is.EqualTo("Pub"));
    }

    [Test]
    public async Task ResolvePageThemeAsync_NoSiteNoThemesOrIgnored_ReturnsNull()
    {
        Assert.That(await Resolver(noSite: true).ResolvePageThemeAsync(Page), Is.Null);
        Assert.That(await Resolver().ResolvePageThemeAsync(Page), Is.EqualTo("Pub"));

        _siteContext.SiteId.Returns(Site);
        _registry.ThemesOf(Site).Returns((SiteThemes?)null);
        var none = new PageThemeResolver(_siteContext, _registry, new ThemeCatalog([]), _routes, Options.Create(new ThemesOptions()));
        Assert.That(await none.ResolvePageThemeAsync(Page), Is.Null);
        _registry.ThemesOf(Arg.Any<Guid?>()).Returns(new SiteThemes("Pub", "Adm"));

        _routes.GetByOwningContentAsync(Page, Arg.Any<CancellationToken>()).Returns([new CMSRouteDTO { Pattern = "/wadmin/x" }]);
        Assert.That(await Resolver(ignore: "Admin").ResolvePageThemeAsync(Page), Is.Null);
        Assert.That(await Resolver(ignore: "All").ResolvePageThemeAsync(Page), Is.Null);
    }

    [Test]
    public async Task ResolvePageThemeAsync_ResolvesInstalledSupportedThemeWhitespaceMissingAndUnsupported()
    {
        Assert.Multiple(async () =>
        {
            Assert.That(await Resolver(catalog: new ThemeCatalog([Theme("Adm", "admin")]), themes: new SiteThemes("  ", "Missing"))
                .ResolvePageThemeAsync(Page), Is.Null);

            Assert.That(await Resolver(catalog: new ThemeCatalog([Theme("Adm", "admin"), Theme("Pub", "public")]), themes: new SiteThemes("Adm", "Pub"))
                .ResolvePageThemeAsync(Page), Is.Null, "an admin-only public theme is not used");

            Assert.That(await Resolver(catalog: new ThemeCatalog([Theme("Pub", "public"), Theme("Adm", "admin")]), themes: new SiteThemes("pub", "adm"))
                .ResolvePageThemeAsync(Page), Is.EqualTo("Pub"), "canonical casing from the catalogue");
        });
    }
}
