using System.Text.Json;

using Microsoft.AspNetCore.Mvc;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Attributes;
using WebWayCMS.Data.Models;
using WebWayCMS.Forms;
using WebWayCMS.ContentZones;
using WebWayCMS.Models.ContentZone;
using WebWayCMS.Models.Page;
using WebWayCMS.Pages;
using WebWayCMS.Services;
using WebWayCMS.Services.Themes;

namespace WebWayCMS.Core.Tests.Themes;

[TestFixture]
public class RegistryThemeViewTests
{
    [Test]
    public async Task PageRegistry_UsesThemeLabelledOptionsWhenAvailable()
    {
        var registry = Substitute.For<IPageControllerRegistry>();
        registry.GetByNameAsync("Generic", Arg.Any<CancellationToken>()).Returns(new PageControllerInfo
        {
            Name = "Generic",
            DisplayName = "Generic",
            Properties = [new FormPropertyInfo { Name = "ViewName", Label = "View" }]
        });
        var themeViews = Substitute.For<IThemeViewDiscovery>();
        themeViews.GetControllerViews("Generic").Returns([new ThemeViewOption("Cards", "Cards (Acme)")]);
        var handler = new PageRegistryHandler(registry, Substitute.For<IViewDiscoveryService>(), themeViews);

        var result = (JsonResult)await handler.GetPropertiesAsync("Generic");

        var json = JsonSerializer.SerializeToElement(result.Value);
        Assert.Multiple(() =>
        {
            Assert.That(json.GetProperty("availableViews")[0].GetProperty("value").GetString(), Is.EqualTo("Cards"));
            Assert.That(json.GetProperty("availableViews")[0].GetProperty("label").GetString(), Is.EqualTo("Cards (Acme)"));
        });
    }

    [Test]
    public async Task ContentZoneRegistry_UsesThemeLabelledOptionsWhenAvailable()
    {
        var widgets = Substitute.For<IWidgetRegistry>();
        widgets.GetByNameAsync("V", Arg.Any<CancellationToken>()).Returns(new WidgetRegistrationInfo
        {
            Name = "V",
            Properties =
            [
                new FormPropertyInfo
                {
                    Name = "ViewName",
                    EditorType = EditorType.ViewPicker,
                    RenderMode = WidgetRenderMode.View,
                    ViewComponentName = "Some",
                }
            ]
        });
        var themeViews = Substitute.For<IThemeViewDiscovery>();
        themeViews.GetAvailableViews("Some", WidgetRenderMode.View).Returns([new ThemeViewOption("Cards", "Cards (Acme)")]);
        var handler = new ContentZoneRegistryHandler(widgets, Substitute.For<IViewDiscoveryService>(), themeViews);

        var result = (JsonResult)await handler.GetPropertiesAsync("V");

        var json = JsonSerializer.SerializeToElement(result.Value);
        Assert.That(json.GetProperty("properties")[0].GetProperty("dropdownOptions").GetProperty("Cards").GetString(),
            Is.EqualTo("Cards (Acme)"));
    }
}
