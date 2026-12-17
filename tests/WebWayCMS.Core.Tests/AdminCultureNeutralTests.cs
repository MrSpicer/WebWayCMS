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
}
