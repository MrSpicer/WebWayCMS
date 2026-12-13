using Microsoft.AspNetCore.Mvc;
using Microsoft.Net.Http.Headers;

using NUnit.Framework;

using WebWayCMS.Controllers;

namespace WebWayCMS.Core.Tests;

[TestFixture]
public class RobotsControllerTests
{
    [Test]
    public void Get_ServesTheDisallowListAsPlainText_Cacheable()
    {
        var controller = new RobotsController
        {
            ControllerContext = new ControllerContext { HttpContext = new MvcHarness().NewHttpContext([]) }
        };

        var result = (ContentResult)controller.Get();

        Assert.Multiple(() =>
        {
            Assert.That(result.ContentType, Is.EqualTo("text/plain; charset=utf-8"));
            Assert.That(result.Content, Is.EqualTo(
                "User-agent: *\nDisallow: /wadmin\nDisallow: /_preview\nDisallow: /Identity\nDisallow: /api\n"));
            Assert.That(controller.Response.Headers[HeaderNames.CacheControl].ToString(), Is.EqualTo("public, max-age=3600"));
        });
    }
}
