using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Data.Services.Themes;
using WebWayCMS.Services.Themes;

namespace WebWayCMS.Kernel.Tests.Themes;

[TestFixture]
public class ThemeSelectionMiddlewareTests
{
    private readonly Guid _site = Guid.NewGuid();
    private ISiteResolver _resolver = null!;
    private ISiteRegistry _registry = null!;
    private ThemeContext _context = null!;

    [SetUp]
    public void SetUp()
    {
        _resolver = Substitute.For<ISiteResolver>();
        _registry = Substitute.For<ISiteRegistry>();
        _context = new ThemeContext();
    }

    private static IThemeCatalog Catalog(params InstalledTheme[] themes) => new ThemeCatalog(themes);

    private static InstalledTheme Theme(string name, params string[] supports)
        => new(new ThemeManifest { Name = name, Supports = supports.ToList() }, name);

    private ThemeSelectionMiddleware Middleware(RequestDelegate next, IThemeCatalog? catalog = null, string? ignore = null)
        => new(next, _resolver, _registry, catalog ?? Catalog(Theme("Pub", "public"), Theme("Adm", "admin")),
            _context, Options.Create(new ThemesOptions { Ignore = ignore }));

    private async Task<string?> InvokeAsync(string path, ThemeSelectionMiddleware? middleware = null, Guid? site = null)
    {
        _resolver.Resolve(Arg.Any<HttpContext>()).Returns(new SiteResolution(site ?? _site, SiteHostnameKind.Both, true, false));
        string? seen = null;
        middleware ??= Middleware(_ =>
        {
            seen = _context.Current;
            return Task.CompletedTask;
        });
        var context = new DefaultHttpContext { Request = { Path = path } };
        await middleware.InvokeAsync(context);
        return seen;
    }

    [Test]
    public void Constructor_And_NullContext_Throw()
    {
        RequestDelegate next = _ => Task.CompletedTask;
        var catalog = Catalog();
        var options = Options.Create(new ThemesOptions());
        Assert.Multiple(() =>
        {
            Assert.That(() => new ThemeSelectionMiddleware(null!, _resolver, _registry, catalog, _context, options), Throws.ArgumentNullException);
            Assert.That(() => new ThemeSelectionMiddleware(next, null!, _registry, catalog, _context, options), Throws.ArgumentNullException);
            Assert.That(() => new ThemeSelectionMiddleware(next, _resolver, null!, catalog, _context, options), Throws.ArgumentNullException);
            Assert.That(() => new ThemeSelectionMiddleware(next, _resolver, _registry, null!, _context, options), Throws.ArgumentNullException);
            Assert.That(() => new ThemeSelectionMiddleware(next, _resolver, _registry, catalog, null!, options), Throws.ArgumentNullException);
            Assert.That(() => new ThemeSelectionMiddleware(next, _resolver, _registry, catalog, _context, null!), Throws.ArgumentNullException);
            Assert.That(() => Middleware(next).InvokeAsync(null!), Throws.ArgumentNullException);
        });
    }

    [TestCase("/", "Pub")]
    [TestCase("", "Pub")]
    [TestCase("/wadmin", "Adm")]
    [TestCase("/WAdmin/pages", "Adm")]
    [TestCase("/api", "Adm")]
    [TestCase("/api/contentzones", "Adm")]
    [TestCase("/apix", "Pub")]
    [TestCase("/wadmin-news", "Pub")]
    [TestCase("/Identity/Account/Login", "Pub")]
    public async Task InvokeAsync_SelectsTheSideByPath(string path, string expected)
    {
        _registry.ThemesOf(_site).Returns(new SiteThemes("Pub", "Adm"));

        Assert.That(await InvokeAsync(path), Is.EqualTo(expected));
    }

    [Test]
    public async Task InvokeAsync_NoSite_DoesNotOpenATTheme()
    {
        _resolver.Resolve(Arg.Any<HttpContext>()).Returns(new SiteResolution(null, null, false, true));
        string? seen = "unset";
        await Middleware(_ =>
        {
            seen = _context.Current;
            return Task.CompletedTask;
        }).InvokeAsync(new DefaultHttpContext());

        Assert.That(seen, Is.Null);
    }

    [Test]
    public async Task InvokeAsync_NoThemeSet_OrUninstalledOrUnsupported_RendersWithoutOne()
    {
        _registry.ThemesOf(_site).Returns(new SiteThemes(null, null));
        Assert.That(await InvokeAsync("/"), Is.Null);

        _registry.ThemesOf(_site).Returns(new SiteThemes("Missing", "Pub"));
        Assert.That(await InvokeAsync("/"), Is.Null);
        Assert.That(await InvokeAsync("/wadmin"), Is.Null, "a public-only theme is not used for the admin");

        _registry.ThemesOf(_site).Returns(new SiteThemes("Adm", "Pub"));
        Assert.That(await InvokeAsync("/"), Is.Null, "an admin-only theme is not used for the public site");

        // Canonical casing from the catalog.
        _registry.ThemesOf(_site).Returns(new SiteThemes("pub", null));
        Assert.That(await InvokeAsync("/"), Is.EqualTo("Pub"));

        _registry.ThemesOf(_site).Returns((SiteThemes?)null);
        Assert.That(await InvokeAsync("/wadmin"), Is.Null);
        Assert.That(await InvokeAsync("/"), Is.Null);
    }

    [TestCase("Admin", null, "Pub")]
    [TestCase("Public", "Adm", null)]
    [TestCase("All", null, null)]
    public async Task InvokeAsync_Ignore_DisablesTheChosenSide(string ignore, string? adminTheme, string? publicTheme)
    {
        _registry.ThemesOf(_site).Returns(new SiteThemes("Pub", "Adm"));

        async Task<string?> RunAsync(string path)
        {
            string? seen = null;
            var middleware = Middleware(_ =>
            {
                seen = _context.Current;
                return Task.CompletedTask;
            }, ignore: ignore);
            await InvokeAsync(path, middleware);
            return seen;
        }

        Assert.Multiple(async () =>
        {
            Assert.That(await RunAsync("/"), Is.EqualTo(publicTheme));
            Assert.That(await RunAsync("/wadmin"), Is.EqualTo(adminTheme));
        });
    }

    [Test]
    public void IsAdminSide_RecognizesTheAdminRoutes()
    {
        Assert.Multiple(() =>
        {
            Assert.That(ThemeSelectionMiddleware.IsAdminSide(null), Is.False);
            Assert.That(ThemeSelectionMiddleware.IsAdminSide("/wadmin/x"), Is.True);
            Assert.That(ThemeSelectionMiddleware.IsAdminSide("/API/x"), Is.True);
            Assert.That(ThemeSelectionMiddleware.IsAdminSide("/Elsewhere"), Is.False);
        });
    }
}
