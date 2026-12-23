using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ApplicationParts;
using Microsoft.AspNetCore.Mvc.Razor;
using Microsoft.AspNetCore.Mvc.ViewEngines;
using Microsoft.Extensions.DependencyInjection;

using NUnit.Framework;

using ThemeFixture;

using WebWayCMS.Services.Themes;
using WebWayCMS.ViewComponents;
using WebWayCMS.Views;

namespace WebWayCMS.Kernel.Tests.Themes;

[TestFixture]
public class ThemeRazorViewEngineTests
{
    private static (IRazorViewEngine Engine, IThemeContext Themes) Build()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        var diagnosticListener = new System.Diagnostics.DiagnosticListener("ThemeTest");
        services.AddSingleton(diagnosticListener);
        services.AddSingleton<System.Diagnostics.DiagnosticSource>(diagnosticListener);
        services.AddControllersWithViews().ConfigureApplicationPartManager(apm =>
        {
            apm.ApplicationParts.Add(new CompiledRazorAssemblyPart(typeof(ContentZoneViewComponent).Assembly));
            apm.ApplicationParts.Add(new CompiledRazorAssemblyPart(FixtureMarker.Assembly));
        });
        services.AddRazorPages();
        var themes = new ThemeContext();
        services.AddSingleton<IThemeContext>(themes);
        services.AddSingleton<IRazorViewEngine, ThemeRazorViewEngine>();
        return (services.BuildServiceProvider().GetRequiredService<IRazorViewEngine>(), themes);
    }

    [Test]
    public void ThemedPath_CoversAllForms()
    {
        Assert.Multiple(() =>
        {
            Assert.That(ThemeRazorViewEngine.ThemedPath(null, "Acme"), Is.Null);
            Assert.That(ThemeRazorViewEngine.ThemedPath("", "Acme"), Is.Null);
            Assert.That(ThemeRazorViewEngine.ThemedPath("/Views/X.cshtml", null), Is.Null);
            Assert.That(ThemeRazorViewEngine.ThemedPath("/Views/X.cshtml", " "), Is.Null);
            Assert.That(ThemeRazorViewEngine.ThemedPath("/Areas/A/Pages/X.cshtml", "Acme"), Is.Null);
            Assert.That(ThemeRazorViewEngine.ThemedPath("/Views/X.cshtml", "Acme"), Is.EqualTo("/Themes/Acme/Views/X.cshtml"));
            Assert.That(ThemeRazorViewEngine.ThemedPath("~/Views/X.cshtml", "Acme"), Is.EqualTo("/Themes/Acme/Views/X.cshtml"));
        });
    }

    [Test]
    public void GetView_AbsolutePath_UsesThemeThenFallsBack()
    {
        var (engine, themes) = Build();

        var baseResult = engine.GetView(null, "/Views/Shared/_Layout.cshtml", true);
        Assert.That(baseResult.Success, Is.True);
        Assert.That(baseResult.View.Path, Is.EqualTo("/Views/Shared/_Layout.cshtml"));

        using (themes.Use("TestTheme"))
        {
            var themedResult = engine.GetView(null, "/Views/Shared/_Layout.cshtml", true);
            Assert.Multiple(() =>
            {
                Assert.That(themedResult.Success, Is.True);
                Assert.That(themedResult.View.Path, Is.EqualTo("/Themes/TestTheme/Views/Shared/_Layout.cshtml"));

                var tilde = engine.GetView(null, "~/Views/Shared/_Layout.cshtml", true);
                Assert.That(tilde.Success, Is.True);
                Assert.That(tilde.View.Path, Is.EqualTo("/Themes/TestTheme/Views/Shared/_Layout.cshtml"));

                var themeOnly = engine.GetView(null, "/Views/Shared/_ThemeOnly.cshtml", true);
                Assert.That(themeOnly.Success, Is.True);
                Assert.That(themeOnly.View.Path, Is.EqualTo("/Themes/TestTheme/Views/Shared/_ThemeOnly.cshtml"));

                var missing = engine.GetView(null, "/Views/Shared/_Missing.cshtml", true);
                Assert.That(missing.Success, Is.False);
            });
        }

        using (themes.Use(null))
        {
            var missingTheme = engine.GetView(null, "/Views/Shared/_ThemeOnly.cshtml", true);
            Assert.That(missingTheme.Success, Is.False);
            Assert.That(engine.GetView(null, "/NotAViewPath.cshtml", true).Success, Is.False);
        }
    }

    [Test]
    public void GetPage_AbsoluteViewPath_UsesThemeThenFallsBack()
    {
        var (engine, themes) = Build();

        var baseResult = engine.GetPage(null, "/Views/Shared/_Layout.cshtml");
        Assert.That(baseResult.Page, Is.Not.Null);

        using (themes.Use("TestTheme"))
        {
            var themed = engine.GetPage(null, "/Views/Shared/_Layout.cshtml");
            Assert.That(themed.Page, Is.Not.Null);
            Assert.That(themed.Name, Is.EqualTo("/Themes/TestTheme/Views/Shared/_Layout.cshtml"));
            Assert.That(engine.GetPage(null, "/Views/Shared/_Missing.cshtml").Page, Is.Null);
            Assert.That(engine.GetPage(null, "/Areas/Test/Pages/Index.cshtml").Page, Is.Null);
        }
    }

    [Test]
    public void Constructor_NullThemeContext_Throws()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        var diagnosticListener = new System.Diagnostics.DiagnosticListener("ThemeTest");
        services.AddSingleton(diagnosticListener);
        services.AddSingleton<System.Diagnostics.DiagnosticSource>(diagnosticListener);
        services.AddControllersWithViews().ConfigureApplicationPartManager(apm =>
            apm.ApplicationParts.Add(new CompiledRazorAssemblyPart(FixtureMarker.Assembly)));
        services.AddRazorPages();
        services.AddSingleton<IThemeContext>(new ThemeContext());
        var sp = services.BuildServiceProvider();

        Assert.That(() => new ThemeRazorViewEngine(
            sp.GetRequiredService<Microsoft.AspNetCore.Mvc.Razor.IRazorPageFactoryProvider>(),
            sp.GetRequiredService<Microsoft.AspNetCore.Mvc.Razor.IRazorPageActivator>(),
            sp.GetRequiredService<System.Text.Encodings.Web.HtmlEncoder>(),
            sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<RazorViewEngineOptions>>(),
            sp.GetRequiredService<Microsoft.Extensions.Logging.ILoggerFactory>(),
            sp.GetRequiredService<System.Diagnostics.DiagnosticListener>(),
            null!), Throws.ArgumentNullException);
    }

}
