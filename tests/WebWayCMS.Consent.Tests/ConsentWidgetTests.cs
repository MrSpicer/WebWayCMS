using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Attributes;
using WebWayCMS.Consent.Configuration;
using WebWayCMS.Consent.Models;
using WebWayCMS.Consent.ViewComponents;
using WebWayCMS.Cookies;
using WebWayCMS.Data.Services.Settings;
using WebWayCMS.Presentation.Tests;

namespace WebWayCMS.Consent.Tests;

[TestFixture]
public class ConsentWidgetTests
{
    private ICookieRegistry _cookies = null!;
    private ISiteSettings _settings = null!;

    [SetUp]
    public void SetUp()
    {
        _cookies = Substitute.For<ICookieRegistry>();
        _cookies.Cookies.Returns([
            new CookieDeclaration("a", "purpose", null, CookieCategory.Statistics),
            new CookieDeclaration("b", "purpose", TimeSpan.FromDays(2), CookieCategory.Preferences),
        ]);
        _settings = Substitute.For<ISiteSettings>();
        _settings.Get(ConsentSettings.PolicyVersionKey).Returns("3");
    }

    private static (T Component, WidgetComponentHarness.Context Widget) Attach<T>(T component, string name, params string[] views)
        where T : ViewComponent
    {
        var widget = WidgetComponentHarness.Attach(component, services => services.AddSingleton<ISiteSettings>(Substitute.For<ISiteSettings>()));
        foreach (var view in views)
            widget.Hit(name, WidgetRenderMode.View, "default", view);
        widget.Hit(name, WidgetRenderMode.Edit, "default", "edit.default");
        return (component, widget);
    }

    [Test]
    public void Banner_DefaultConstructor_Works()
    {
        var component = new ConsentBannerViewComponent();
        Attach(component, "ConsentBanner", "view.default");
        Assert.That(component, Is.Not.Null);
    }

    [Test]
    public void Banner_RendersModelWithPolicyVersionAndConfig()
    {
        var component = new ConsentBannerViewComponent(_cookies, _settings);
        Attach(component, "ConsentBanner", "view.default");

        var result = component.Invoke();

        var model = (ConsentBannerViewModel)ViewComponentHarness.Model(result)!;
        Assert.Multiple(() =>
        {
            Assert.That(model.Version, Is.EqualTo("3"));
            Assert.That(model.ConfigJson, Does.Contain("\"version\":\"3\""));
        });
    }

    [Test]
    public void Banner_EditMode_RendersEditView()
    {
        var component = new ConsentBannerViewComponent(_cookies, _settings);
        Attach(component, "ConsentBanner", "view.default");
        component.ViewComponentContext.ViewData["ContentZone:RenderMode"] = WidgetRenderMode.Edit;

        var result = component.Invoke(new ConsentBannerConfiguration());

        Assert.That(ViewComponentHarness.ViewName(result), Is.EqualTo("edit.default"));
    }

    [Test]
    public void CookieList_RendersDeclaredCookies()
    {
        var component = new CookieListViewComponent(_cookies, _settings);
        Attach(component, "CookieList", "view.default");

        var result = component.Invoke();

        var model = (CookieListViewModel)ViewComponentHarness.Model(result)!;
        Assert.Multiple(() =>
        {
            Assert.That(model.Cookies, Has.Count.EqualTo(2));
            Assert.That(model.Version, Is.EqualTo("3"));
        });
    }

    [Test]
    public void CookieList_WithoutRegistry_RendersEmptyAndEdit()
    {
        var component = new CookieListViewComponent();
        Attach(component, "CookieList", "view.default");
        var model = (CookieListViewModel)ViewComponentHarness.Model(component.Invoke())!;
        Assert.That(model.Cookies, Is.Empty);

        component.ViewComponentContext.ViewData["ContentZone:RenderMode"] = WidgetRenderMode.Edit;
        Assert.That(ViewComponentHarness.ViewName(component.Invoke(new CookieListConfiguration())), Is.EqualTo("edit.default"));
    }
}
