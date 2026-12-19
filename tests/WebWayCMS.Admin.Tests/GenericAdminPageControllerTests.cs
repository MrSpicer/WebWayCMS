using Microsoft.AspNetCore.Mvc;

using NUnit.Framework;

using WebWayCMS.Controllers;
using WebWayCMS.Data.Models;

namespace WebWayCMS.Core.Tests;

[TestFixture]
public class GenericAdminPageControllerTests
{
    private static GenericAdminPageController Controller(PageDTO? page)
    {
        var controller = new GenericAdminPageController();
        new MvcHarness().Configure(controller, ["Admin"]);
        if (page != null)
            controller.HttpContext.Items["CMS:PageData"] = page;
        return controller;
    }

    private static PageDTO Page(string? viewName)
        => new() { ViewName = viewName, Version = new ContentVersion { Title = "T", Node = new ContentNode { Id = Guid.NewGuid() } } };

    [Test]
    public async Task Index_RendersThePagesView_OrTheDefaultOne()
    {
        var custom = (ViewResult)await Controller(Page("Custom")).Index();
        var plain = (ViewResult)await Controller(Page(null)).Index();
        var noPage = (ViewResult)await Controller(null).Index();

        Assert.Multiple(() =>
        {
            Assert.That(custom.ViewName, Is.EqualTo("Custom"));
            Assert.That(plain.ViewName, Is.Null);
            Assert.That(noPage.Model, Is.InstanceOf<GenericPageConfiguration>());
        });
    }
}
