using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Routing;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Admin.Variants;
using WebWayCMS.Controllers.Admin.Handlers;

namespace WebWayCMS.Core.Tests;

[TestFixture]
public class AdminCultureNeutralTests
{
    private static ControllerActionDescriptor Action(string controller, string action)
        => new() { ControllerName = controller, ActionName = action };

    private static IAdminHandlerRegistry RegistryWithNeutralWidgets()
    {
        var registry = Substitute.For<IAdminHandlerRegistry>();
        var pages = Substitute.For<IAdminCrudHandler>();
        registry.GetHandler("pages").Returns(pages);
        registry.GetHandler("unknown").Returns((IAdminCrudHandler?)null);
        var widgets = Substitute.For<IAdminCrudHandler>();
        widgets.IsCultureNeutral.Returns(true);
        registry.GetHandler("widgets").Returns(widgets);
        return registry;
    }

    [Test]
    public void IsNeutralAction_RegistryForm_KeepsTheSelectedVariant()
    {
        var routeValues = new RouteValueDictionary { ["contentType"] = "widgets" };

        var neutral = AdminCultureNeutral.IsNeutralAction(
            Action("AdminContent", "RegistryForm"), routeValues, RegistryWithNeutralWidgets());

        Assert.That(neutral, Is.False);
    }

    [Test]
    public void IsNeutralAction_NeutralWidgetsList_IsNeutral()
    {
        var routeValues = new RouteValueDictionary { ["contentType"] = "widgets" };

        var neutral = AdminCultureNeutral.IsNeutralAction(
            Action("AdminContent", "Index"), routeValues, RegistryWithNeutralWidgets());

        Assert.That(neutral, Is.True);
    }

    [Test]
    public void IsNeutral_NothingToLookAt_IsFalse()
    {
        var registry = RegistryWithNeutralWidgets();
        Assert.Multiple(() =>
        {
            Assert.That(AdminCultureNeutral.IsNeutralRequest(null, registry), Is.False);
            Assert.That(AdminCultureNeutral.IsNeutralRequest(new DefaultHttpContext(), null), Is.False);
            Assert.That(AdminCultureNeutral.IsNeutralAction(null, [], null), Is.False);
            Assert.That(AdminCultureNeutral.IsNeutralRoute(null, registry), Is.False);
            Assert.That(AdminCultureNeutral.IsNeutralRoute([], null), Is.False);
        });
    }

    [Test]
    public void IsNeutral_TheSingleZoneEditor_ByActionOrByRoute()
    {
        var registry = RegistryWithNeutralWidgets();
        Assert.Multiple(() =>
        {
            Assert.That(AdminCultureNeutral.IsNeutralAction(Action("AdminContentZone", "ZoneEdit"), [], registry), Is.True);
            Assert.That(AdminCultureNeutral.IsNeutralAction(Action("AdminContentZone", "PageZones"), [], registry), Is.False);
            Assert.That(AdminCultureNeutral.IsNeutralRoute(new() { ["controller"] = "AdminContentZone", ["action"] = "ZoneEdit" }, registry), Is.True);
            Assert.That(AdminCultureNeutral.IsNeutralRoute(new() { ["contentType"] = 5 }, registry), Is.False);
            Assert.That(AdminCultureNeutral.IsNeutralRoute(new() { ["contentType"] = "pages" }, registry), Is.False);
            Assert.That(AdminCultureNeutral.IsNeutralRoute(new() { ["contentType"] = "unknown" }, registry), Is.False);
        });
    }

    [Test]
    public void IsNeutralRequest_ReadsTheEndpointAndTheRoute()
    {
        var http = new DefaultHttpContext();
        http.Request.RouteValues["contentType"] = "widgets";
        var byRoute = AdminCultureNeutral.IsNeutralRequest(http, RegistryWithNeutralWidgets());
        http.SetEndpoint(new Endpoint(null, new EndpointMetadataCollection(Action("AdminContent", "RegistryForm")), "form"));

        Assert.Multiple(() =>
        {
            Assert.That(byRoute, Is.True);
            Assert.That(AdminCultureNeutral.IsNeutralRequest(http, RegistryWithNeutralWidgets()), Is.False);
        });
    }
}
