using Microsoft.AspNetCore.Mvc;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Controllers;
using WebWayCMS.Data.Services.Settings;

namespace WebWayCMS.Core.Tests;

[TestFixture]
public class RobotsSiteSettingsTests
{
    [Test]
    public void BodyFor_AddsExtraDisallowEntries_AndIgnoresEmptyOrDuplicate()
    {
        var settings = Substitute.For<ISiteSettings>();
        settings.Get("Robots:Disallow").Returns("/private, /admin, /private");
        settings.Get("Robots:ExtraDisallow").Returns("; /extra ;");
        var empty = Substitute.For<ISiteSettings>();
        empty.Get("Robots:Disallow").Returns("");
        var oneKey = Substitute.For<ISiteSettings>();
        oneKey.Get("Robots:ExtraDisallow").Returns("/only");
        var body = RobotsController.BodyFor(settings);

        Assert.Multiple(() =>
        {
            Assert.That(RobotsController.BodyFor(null), Is.EqualTo(RobotsController.Body));
            Assert.That(body, Does.Contain("Disallow: /private\n"));
            Assert.That(body, Does.Contain("Disallow: /extra\n"));
            Assert.That(body.Split("Disallow: /private").Length - 1, Is.EqualTo(1));
            Assert.That(RobotsController.BodyFor(Substitute.For<ISiteSettings>()), Is.EqualTo(RobotsController.Body));
            Assert.That(RobotsController.BodyFor(empty), Is.EqualTo(RobotsController.Body));
            Assert.That(RobotsController.BodyFor(oneKey), Does.Contain("Disallow: /only"));
        });
    }

    [Test]
    public void Get_WithSiteSettings_ServesTheOverriddenBody()
    {
        var settings = Substitute.For<ISiteSettings>();
        settings.Get("Robots:Disallow").Returns("/secret");
        var controller = new RobotsController(settings)
        {
            ControllerContext = new ControllerContext { HttpContext = new MvcHarness().NewHttpContext([]) }
        };

        var result = (ContentResult)controller.Get();
        Assert.That(result.Content, Does.Contain("Disallow: /secret"));
    }
}
