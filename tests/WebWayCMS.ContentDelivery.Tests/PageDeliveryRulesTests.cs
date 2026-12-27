using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.Options;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Controllers;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;
using WebWayCMS.Pages;
using WebWayCMS.Services.Permissions;

namespace WebWayCMS.ContentDelivery.Tests;

[TestFixture]
public class PageDeliveryRulesTests
{
    private class Open
    {
        public void Index() { }

        [Authorize]
        public void Other() { }
    }

    [RequirePermission("admin.use")]
    private class Protected;

    private sealed class Inherited : Protected;

    private sealed class ProtectedAction
    {
        [Authorize]
        public void Index() { }
    }

    [AdminHostOnly]
    private sealed class AdminOnly;

    private sealed class FilterAttribute : Attribute, IAuthorizationFilter
    {
        public void OnAuthorization(AuthorizationFilterContext context) { }
    }

    [Filter]
    private sealed class Filtered;

    private IPageControllerRegistry _pageTypes = null!;
    private ICMSRouteRegistry _routes = null!;
    private PageDeliveryRules _rules = null!;

    [SetUp]
    public void SetUp()
    {
        _pageTypes = Substitute.For<IPageControllerRegistry>();
        _pageTypes.GetByNameAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns((PageControllerInfo?)null);
        _pageTypes.GetByNameAsync("Open", Arg.Any<CancellationToken>()).Returns(new PageControllerInfo { ControllerType = typeof(Open) });
        _pageTypes.GetByNameAsync("Protected", Arg.Any<CancellationToken>()).Returns(new PageControllerInfo { ControllerType = typeof(Protected) });
        _routes = Substitute.For<ICMSRouteRegistry>();
        _routes.GetActiveRoutesAsync(Arg.Any<CancellationToken>()).Returns([]);
        _rules = new PageDeliveryRules(_pageTypes, _routes, Options.Create(new AdminPathOptions()));
    }

    private static PageDTO Page(string controller) => new() { ControllerName = controller, Version = new ContentVersion { NodeId = Guid.NewGuid() } };

    [Test]
    public async Task DeliveredAsync_LeavesOutProtected_Unknown_AndAdminPages()
    {
        var (open, protectedPage, gone, admin) = (Page("Open"), Page("Protected"), Page("Gone"), Page("Open"));
        _routes.GetActiveRoutesAsync(Arg.Any<CancellationToken>()).Returns(
        [
            new CMSRouteDTO { Pattern = "/about", OwningContentNodeId = open.Version.NodeId },
            new CMSRouteDTO { Pattern = "/wadmin/users", OwningContentNodeId = admin.Version.NodeId },
        ]);

        Assert.That(await _rules.DeliveredAsync([open, protectedPage, gone, admin]), Is.EqualTo(new[] { open }));
    }

    [TestCase(typeof(Open), true)]
    [TestCase(typeof(Protected), false)]
    [TestCase(typeof(Inherited), false)]
    [TestCase(typeof(ProtectedAction), false)]
    [TestCase(typeof(AdminOnly), false)]
    [TestCase(typeof(Filtered), false)]
    [TestCase(typeof(object), false)]
    public void IsPublic_ReadsTheControllersAttributes(Type controller, bool expected)
        => Assert.That(PageDeliveryRules.IsPublic(controller), Is.EqualTo(expected));

    [Test]
    public void Constructor_RequiresItsServices()
    {
        var options = Options.Create(new AdminPathOptions());
        Assert.Multiple(() =>
        {
            Assert.That(() => new PageDeliveryRules(null!, _routes, options), Throws.ArgumentNullException);
            Assert.That(() => new PageDeliveryRules(_pageTypes, null!, options), Throws.ArgumentNullException);
            Assert.That(() => new PageDeliveryRules(_pageTypes, _routes, null!), Throws.ArgumentNullException);
        });
    }
}
