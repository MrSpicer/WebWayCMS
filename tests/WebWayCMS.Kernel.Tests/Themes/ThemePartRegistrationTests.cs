using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Mvc.ApplicationParts;
using Microsoft.AspNetCore.Mvc.Razor;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

using NUnit.Framework;

using ThemeFixture;

using WebWayCMS.Services.Themes;

namespace WebWayCMS.Kernel.Tests.Themes;

[TestFixture]
public class ThemePartRegistrationTests
{
    private static WebApplicationBuilder Host(bool foundByMvc = false, bool runtimeCompilation = false)
    {
        var builder = WebApplication.CreateBuilder();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:DefaultConnection"] = "Host=localhost;Database=none",
        });
        var mvc = builder.Services.AddControllersWithViews();
        if (foundByMvc)
            mvc.ConfigureApplicationPartManager(apm => apm.ApplicationParts.Add(new AssemblyPart(FixtureMarker.Assembly)));
        builder.Services.AddWebWayCmsRendering(builder.Configuration, cms => cms.AddTheme(FixtureMarker.Assembly));
        if (runtimeCompilation)
            mvc.AddRazorRuntimeCompilation();
        return builder;
    }

    [TestCase(false)]
    [TestCase(true, Description = "MVC adds a referenced theme package's assembly by itself")]
    public void ATheme_IsRegisteredForItsViewsOnly(bool foundByMvc)
    {
        using var app = Host(foundByMvc).Build();

        var parts = app.Services.GetRequiredService<ApplicationPartManager>().ApplicationParts
            .Where(p => p.Name == FixtureMarker.Assembly.GetName().Name).ToList();

        Assert.That(parts.Select(p => p.GetType()), Is.EqualTo(new[] { typeof(CompiledRazorAssemblyPart) }));
    }

    [TestCase(false)]
    [TestCase(true, Description = "a host may turn on runtime compilation in Development")]
    public void AThemesViews_AreFound_WithAndWithoutRuntimeCompilation(bool runtimeCompilation)
    {
        using var app = Host(runtimeCompilation: runtimeCompilation).Build();
        var engine = app.Services.GetRequiredService<IRazorViewEngine>();

        using (app.Services.GetRequiredService<IThemeContext>().Use("TestTheme"))
        {
            var layout = engine.GetView(null, "/Views/Shared/_Layout.cshtml", true);
            Assert.That(layout.View?.Path, Is.EqualTo("/Themes/TestTheme/Views/Shared/_Layout.cshtml"));
        }
        Assert.That(engine.GetView(null, "/Views/Shared/_ThemeOnly.cshtml", true).Success, Is.False);
    }
}
