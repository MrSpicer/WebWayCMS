using Microsoft.AspNetCore.Http;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Attributes;
using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Data.Services.Themes;
using WebWayCMS.Services;
using WebWayCMS.Services.Themes;

namespace WebWayCMS.Core.Tests.Themes;

[TestFixture]
public class ThemeViewDiscoveryTests
{
    private static readonly Guid SiteId = Guid.NewGuid();

    private IViewDiscoveryService _discovery = null!;
    private ThemeContext _themes = null!;
    private ISiteContext _siteContext = null!;
    private ISiteRegistry _registry = null!;
    private IHttpContextAccessor _accessor = null!;
    private DefaultHttpContext _http = null!;

    [SetUp]
    public void SetUp()
    {
        _themes = new ThemeContext();
        _http = new DefaultHttpContext();
        _accessor = Substitute.For<IHttpContextAccessor>();
        _accessor.HttpContext.Returns(_http);
        _siteContext = Substitute.For<ISiteContext>();
        _siteContext.SiteId.Returns(SiteId);
        _registry = Substitute.For<ISiteRegistry>();
        _discovery = Substitute.For<IViewDiscoveryService>();
        _discovery.GetAvailableViews(Arg.Any<string>(), Arg.Any<WidgetRenderMode>())
            .Returns(_ => Views(_themes.Current));
        _discovery.GetControllerViews(Arg.Any<string>()).Returns(_ => Views(_themes.Current));
        _discovery.GetLayouts().Returns(_ => Layouts(_themes.Current));
    }

    private static IReadOnlyList<string> Views(string? theme) => theme switch
    {
        null => ["Base"],
        "Pub" => ["Base", "PubOnly", "SharedOnly"],
        "Adm" => ["Base", "AdmOnly", "SharedOnly"],
        _ => ["Base"],
    };

    private static IReadOnlyList<string> Layouts(string? theme) => theme switch
    {
        null => ["BaseLayout"],
        "Pub" => ["BaseLayout", "PubLayout"],
        _ => ["BaseLayout", "AdmLayout"],
    };

    private static IThemeCatalog Catalog(params InstalledTheme[] themes) => new ThemeCatalog(themes);

    private static InstalledTheme Theme(string name, params string[] supports)
        => new(new ThemeManifest { Name = name, Supports = supports.ToList() }, name);

    private ThemeViewDiscovery Service(IThemeCatalog? catalog = null, bool accessor = true, bool noContext = false, bool noRegistry = false)
        => new(_discovery, _themes, noContext ? null : _siteContext, noRegistry ? null : _registry, catalog, accessor ? _accessor : null);

    [Test]
    public void GetAvailableViews_NoPage_OffersBaseAndThemesLabelled()
    {
        _registry.ThemesOf(SiteId).Returns(new SiteThemes("pub", "adm"));
        var service = Service(Catalog(Theme("Pub", "public"), Theme("Adm", "admin")));

        var views = service.GetAvailableViews("Widget", WidgetRenderMode.View);
        var controls = service.GetControllerViews("Home");
        var layouts = service.GetLayouts();

        Assert.Multiple(() =>
        {
            Assert.That(views.Select(v => (v.Value, v.Label)), Is.EqualTo(new[]
            {
                ("Base", "Base"),
                ("AdmOnly", "AdmOnly (Adm)"),
                ("PubOnly", "PubOnly (Pub)"),
                ("SharedOnly", "SharedOnly (Pub, Adm)"),
            }));
            Assert.That(controls.Select(v => v.Value), Is.EqualTo(new[] { "Base", "AdmOnly", "PubOnly", "SharedOnly" }));
            Assert.That(layouts.Select(v => (v.Value, v.Label)), Is.EqualTo(new[]
            {
                ("BaseLayout", "BaseLayout"),
                ("AdmLayout", "AdmLayout (Adm)"),
                ("PubLayout", "PubLayout (Pub)"),
            }));
        });
    }

    [Test]
    public void GetAvailableViews_NoSiteOrNoThemes_YieldsBaseOnly()
    {
        _siteContext.SiteId.Returns((Guid?)null);
        Assert.That(Service().GetAvailableViews("Widget", WidgetRenderMode.View).Select(v => v.Value), Is.EqualTo(new[] { "Base" }));

        _siteContext.SiteId.Returns(SiteId);
        _registry.ThemesOf(SiteId).Returns((SiteThemes?)null);
        Assert.That(Service().GetAvailableViews("Widget", WidgetRenderMode.View).Select(v => v.Value), Is.EqualTo(new[] { "Base" }));
        Assert.That(Service(noContext: true).GetAvailableViews("Widget", WidgetRenderMode.View).Select(v => v.Value), Is.EqualTo(new[] { "Base" }));
        Assert.That(Service(noRegistry: true).GetAvailableViews("Widget", WidgetRenderMode.View).Select(v => v.Value), Is.EqualTo(new[] { "Base" }));
        Assert.That(Service(accessor: false).GetAvailableViews("Widget", WidgetRenderMode.View).Select(v => v.Value), Is.EqualTo(new[] { "Base" }));

        _registry.ThemesOf(SiteId).Returns(new SiteThemes(null, "Pub"));
        Assert.That(Service().GetAvailableViews("Widget", WidgetRenderMode.View).Select(v => v.Value), Does.Contain("PubOnly"));
    }

    [Test]
    public void GetAvailableViews_InstalledSupportAndCatalogNull_AreHandled()
    {
        _registry.ThemesOf(SiteId).Returns(new SiteThemes("Pub", "Pub"));
        var one = Service(Catalog(Theme("Pub", "public")));
        Assert.That(one.GetAvailableViews("Widget", WidgetRenderMode.View).Select(v => v.Label), Is.EqualTo(new[] { "Base", "PubOnly (Pub)", "SharedOnly (Pub)" }));

        _registry.ThemesOf(SiteId).Returns(new SiteThemes("Missing", "Adm"));
        var skipped = Service(Catalog(Theme("Adm", "admin")));
        Assert.That(skipped.GetAvailableViews("Widget", WidgetRenderMode.View).Select(v => v.Value), Does.Contain("AdmOnly"));

        _registry.ThemesOf(SiteId).Returns(new SiteThemes("Pub", "Adm"));
        var unfiltered = Service(catalog: null);
        Assert.That(unfiltered.GetAvailableViews("Widget", WidgetRenderMode.View).Select(v => v.Value), Does.Contain("PubOnly"));
    }

    [Test]
    public void GetAvailableViews_PageScoped_OffersOnlyThatTheme()
    {
        _registry.ThemesOf(SiteId).Returns(new SiteThemes("Pub", "Adm"));
        var service = Service();

        using (_themes.UseForPage("Pub"))
            Assert.That(service.GetAvailableViews("Widget", WidgetRenderMode.View).Select(v => (v.Value, v.Label)),
                Is.EqualTo(new[] { ("Base", "Base"), ("PubOnly", "PubOnly"), ("SharedOnly", "SharedOnly") }));

        _http.Items[PageThemeRequest.ItemKey] = "Adm";
        Assert.That(service.GetAvailableViews("Widget", WidgetRenderMode.View).Select(v => (v.Value, v.Label)),
            Is.EqualTo(new[] { ("Base", "Base"), ("AdmOnly", "AdmOnly"), ("SharedOnly", "SharedOnly") }));

        _http.Items[PageThemeRequest.ItemKey] = null;
        Assert.That(service.GetAvailableViews("Widget", WidgetRenderMode.View).Select(v => v.Value), Is.EqualTo(new[] { "Base" }));
    }

    [TestCase(null, false)]
    [TestCase(" ", false)]
    [TestCase("PubLayout", false)]
    [TestCase("Missing", true)]
    public void IsLayoutMissingFromPublicTheme_ChecksThePublicTheme(string? layout, bool expected)
    {
        _registry.ThemesOf(SiteId).Returns(new SiteThemes("Pub", "Adm"));
        Assert.That(Service(Catalog(Theme("Pub", "public", "admin"))).IsLayoutMissingFromPublicTheme(layout!), Is.EqualTo(expected));
    }

    [Test]
    public void IsLayoutMissingFromPublicTheme_NoSiteCatalogOrUnsupported_PublicThemeUsesBase()
    {
        _registry.ThemesOf(SiteId).Returns(new SiteThemes("Pub", "Adm"));
        Assert.That(Service(catalog: null).IsLayoutMissingFromPublicTheme("PubLayout"), Is.False);

        _registry.ThemesOf(SiteId).Returns(new SiteThemes("Adm", "Adm"));
        Assert.That(Service(Catalog(Theme("Adm", "admin"))).IsLayoutMissingFromPublicTheme("PubLayout"), Is.True);

        _siteContext.SiteId.Returns((Guid?)null);
        Assert.That(Service().IsLayoutMissingFromPublicTheme("BaseLayout"), Is.False);

        Assert.That(Service(noContext: true).IsLayoutMissingFromPublicTheme("BaseLayout"), Is.False);
        _siteContext.SiteId.Returns(SiteId);
        Assert.That(Service(noRegistry: true).IsLayoutMissingFromPublicTheme("BaseLayout"), Is.False);
        _registry.ThemesOf(SiteId).Returns((SiteThemes?)null);
        Assert.That(Service().IsLayoutMissingFromPublicTheme("BaseLayout"), Is.False);
    }

    [Test]
    public void Constructor_NullArguments_Throw()
    {
        Assert.Multiple(() =>
        {
            Assert.That(() => new ThemeViewDiscovery(null!, _themes), Throws.ArgumentNullException);
            Assert.That(() => new ThemeViewDiscovery(_discovery, null!), Throws.ArgumentNullException);
        });
    }

    [TestCase("Public", new[] { "Base", "AdmOnly", "SharedOnly" }, true)]
    [TestCase("Admin", new[] { "Base", "PubOnly", "SharedOnly" }, false)]
    [TestCase("All", new[] { "Base" }, true)]
    public void ASideThatIgnoresThemes_OffersNothingOfItsTheme(string ignore, string[] expected, bool layoutMissing)
    {
        _registry.ThemesOf(SiteId).Returns(new SiteThemes("Pub", "Adm"));
        var service = new ThemeViewDiscovery(_discovery, _themes, _siteContext, _registry,
            Catalog(Theme("Pub", "public"), Theme("Adm", "admin")), _accessor,
            Microsoft.Extensions.Options.Options.Create(new ThemesOptions { Ignore = ignore }));

        Assert.Multiple(() =>
        {
            Assert.That(service.GetAvailableViews("Widget", WidgetRenderMode.View).Select(v => v.Value), Is.EqualTo(expected));
            Assert.That(service.IsLayoutMissingFromPublicTheme("PubLayout"), Is.EqualTo(layoutMissing));
        });
    }
}
