using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Admin.Variants;
using WebWayCMS.Controllers.Admin;
using WebWayCMS.Controllers.Admin.Handlers;
using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Data.Services.Variants;

namespace WebWayCMS.Core.Tests;

[TestFixture]
public class AdminCultureControllerTests
{
    private static readonly SiteCultureInfo English = new("en-us", true, 0);
    private static readonly SiteCultureInfo French = new("fr-ca", false, 1);

    private static AdminCultureController Build(params SiteCultureInfo[] cultures)
    {
        var site = Substitute.For<ISiteContext>();
        site.Cultures.Returns(cultures.ToList());
        var controller = new AdminCultureController(site);
        new MvcHarness().Configure(controller, ["Admin"]);
        controller.Url = new UrlHelper(controller.ControllerContext);
        return controller;
    }

    [Test]
    public void Constructor_Null_Throws()
        => Assert.That(() => new AdminCultureController(null!), Throws.ArgumentNullException);

    [TestCase(null)]
    [TestCase("")]
    [TestCase("not a tag")]
    [TestCase("de")]
    public void Change_DisabledOrInvalidCulture_ReturnsBadRequestAndSetsNoCookie(string? culture)
    {
        var controller = Build(English, French);

        var result = controller.Change(culture, "/wadmin/pages");

        Assert.Multiple(() =>
        {
            Assert.That(result, Is.InstanceOf<BadRequestObjectResult>());
            Assert.That(controller.Response.Headers.SetCookie.ToString(), Does.Not.Contain(AdminCultureSelection.CookieName));
        });
    }

    [Test]
    public void Change_EnabledCulture_SetsTheCookieAndRedirectsToTheReturnUrl()
    {
        var controller = Build(English, French);

        var result = controller.Change("fr-ca", "/wadmin/pages/edit/123?segment=seg");

        Assert.Multiple(() =>
        {
            Assert.That(result, Is.InstanceOf<LocalRedirectResult>());
            Assert.That(((LocalRedirectResult)result).Url, Is.EqualTo("/wadmin/pages/versions/123?segment=seg"));
            Assert.That(controller.Response.Headers.SetCookie.ToString(),
                Does.Contain($"{AdminCultureSelection.CookieName}=fr-ca"));
        });
    }

    [Test]
    public void Change_Stay_ReturnsToTheSameItemScreen()
    {
        var controller = Build(English, French);

        var result = controller.Change("fr-ca", "/wadmin/contentzones/page/123?segment=seg&culture=en-us", stay: true);

        Assert.Multiple(() =>
        {
            Assert.That(((LocalRedirectResult)result).Url, Is.EqualTo("/wadmin/contentzones/page/123?segment=seg"));
            Assert.That(controller.Response.Headers.SetCookie.ToString(), Does.Contain($"{AdminCultureSelection.CookieName}=fr-ca"));
        });
    }

    [Test]
    public void Change_NonContentTypeEditScreen_StaysOnTheSameScreen()
    {
        var site = Substitute.For<ISiteContext>();
        site.Cultures.Returns([English, French]);
        var handlers = Substitute.For<IAdminHandlerRegistry>();
        handlers.GetHandler("pages").Returns(Substitute.For<IAdminCrudHandler>());
        handlers.GetHandler("users").Returns((IAdminCrudHandler?)null);
        var controller = new AdminCultureController(site, handlers);
        new MvcHarness().Configure(controller, ["Admin"]);
        controller.Url = new UrlHelper(controller.ControllerContext);

        var user = (LocalRedirectResult)controller.Change("fr-ca", "/wadmin/users/edit/123?culture=fr");
        var page = (LocalRedirectResult)controller.Change("fr-ca", "/wadmin/pages/edit/123");

        Assert.Multiple(() =>
        {
            Assert.That(user.Url, Is.EqualTo("/wadmin/users/edit/123"));
            Assert.That(page.Url, Is.EqualTo("/wadmin/pages/versions/123"));
        });
    }

    [Test]
    public void Change_CultureNeutralEditScreen_StaysOnTheSameScreen()
    {
        var site = Substitute.For<ISiteContext>();
        site.Cultures.Returns([English, French]);
        var widgets = Substitute.For<IAdminCrudHandler>();
        widgets.IsCultureNeutral.Returns(true);
        var handlers = Substitute.For<IAdminHandlerRegistry>();
        handlers.GetHandler("widgets").Returns(widgets);
        var controller = new AdminCultureController(site, handlers);
        new MvcHarness().Configure(controller, ["Admin"]);
        controller.Url = new UrlHelper(controller.ControllerContext);

        var result = (LocalRedirectResult)controller.Change("fr-ca", "/wadmin/widgets/edit/123");

        Assert.That(result.Url, Is.EqualTo("/wadmin/widgets/edit/123"));
    }

    [Test]
    public void Change_DefaultCultureTag_IsAccepted()
    {
        var controller = Build(English, French);

        controller.Change("en-us", "/wadmin/pages");

        Assert.That(controller.Response.Headers.SetCookie.ToString(),
            Does.Contain($"{AdminCultureSelection.CookieName}=en-us"));
    }

    [TestCase("https://evil.example/")]
    [TestCase("//evil.example/")]
    [TestCase(null)]
    public void Change_ForeignOrMissingReturnUrl_RedirectsToTheDashboard(string? returnUrl)
    {
        var controller = Build(English, French);

        var result = (LocalRedirectResult)controller.Change("fr-ca", returnUrl);

        Assert.That(result.Url, Is.EqualTo("/wadmin"));
    }
}
