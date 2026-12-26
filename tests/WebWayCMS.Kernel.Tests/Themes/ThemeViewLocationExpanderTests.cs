using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Razor;
using Microsoft.Extensions.DependencyInjection;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Services.Themes;
using WebWayCMS.Views;

namespace WebWayCMS.Kernel.Tests.Themes;

[TestFixture]
public class ThemeViewLocationExpanderTests
{
    private static ViewLocationExpanderContext Context()
        => new(new ActionContext(), "Index", "Home", null, null, true)
        {
            Values = new Dictionary<string, string?>(),
        };

    [Test]
    public void PopulateValues_NullArguments_Throw()
    {
        Assert.That(() => new ThemeViewLocationExpander().PopulateValues(null!), Throws.ArgumentNullException);
    }

    [Test]
    public void PopulateValues_WritesAmbientTheme()
    {
        var extractor = new ThemeViewLocationExpander();
        var context = Context();

        extractor.PopulateValues(context);
        Assert.That(context.Values[ThemeViewLocationExpander.ThemeKey], Is.Null);

        using (new ThemeContext().Use("Acme"))
        {
            extractor.PopulateValues(context);
            Assert.That(context.Values[ThemeViewLocationExpander.ThemeKey], Is.EqualTo("Acme"));
        }
    }

    [Test]
    public void ExpandViewLocations_NullArguments_Throw()
    {
        var extractor = new ThemeViewLocationExpander();
        Assert.Multiple(() =>
        {
            Assert.That(() => extractor.ExpandViewLocations(null!, []), Throws.ArgumentNullException);
            Assert.That(() => extractor.ExpandViewLocations(Context(), null!), Throws.ArgumentNullException);
        });
    }

    [Test]
    public void ExpandViewLocations_PrefixesThemeLocationsWhenSet()
    {
        var extractor = new ThemeViewLocationExpander();
        var context = Context();
        var locations = new[] { "/Views/{1}/{0}.cshtml", "~/Views/Shared/{0}.cshtml" };

        var none = extractor.ExpandViewLocations(context, locations).ToList();
        Assert.That(none, Is.EqualTo(locations));

        context.Values[ThemeViewLocationExpander.ThemeKey] = "Acme";
        var themed = extractor.ExpandViewLocations(context, locations).ToList();
        Assert.That(themed, Is.EqualTo(new[]
        {
            "/Themes/Acme/Views/{1}/{0}.cshtml",
            "/Views/{1}/{0}.cshtml",
            "/Themes/Acme/Views/Shared/{0}.cshtml",
            "~/Views/Shared/{0}.cshtml",
        }));
    }

    [Test]
    public void PopulateValues_ReadsTheHostsOwnThemeContext()
    {
        var themes = Substitute.For<IThemeContext>();
        themes.Current.Returns("Host");
        var http = new DefaultHttpContext { RequestServices = new ServiceCollection().AddSingleton(themes).BuildServiceProvider() };
        var context = new ViewLocationExpanderContext(new ActionContext { HttpContext = http }, "Index", "Home", null, null, true)
        {
            Values = new Dictionary<string, string?>(),
        };

        using (new ThemeContext().Use("Ambient"))
        {
            new ThemeViewLocationExpander().PopulateValues(context);
            Assert.That(context.Values[ThemeViewLocationExpander.ThemeKey], Is.EqualTo("Host"));

            http.RequestServices = new ServiceCollection().BuildServiceProvider();
            new ThemeViewLocationExpander().PopulateValues(context);
            Assert.That(context.Values[ThemeViewLocationExpander.ThemeKey], Is.EqualTo("Ambient"));
        }
    }

    [Test]
    public void ExpandViewLocations_AreaLocations_AreThemedToo()
    {
        var context = Context();
        context.Values[ThemeViewLocationExpander.ThemeKey] = "Acme";

        var themed = new ThemeViewLocationExpander().ExpandViewLocations(context,
            ["/Areas/{2}/Views/{1}/{0}.cshtml", "/Areas/{2}/Pages/Shared/{0}.cshtml"]);

        Assert.That(themed, Is.EqualTo(new[]
        {
            "/Themes/Acme/Areas/{2}/Views/{1}/{0}.cshtml",
            "/Areas/{2}/Views/{1}/{0}.cshtml",
            "/Themes/Acme/Areas/{2}/Pages/Shared/{0}.cshtml",
            "/Areas/{2}/Pages/Shared/{0}.cshtml",
        }));
    }
}
