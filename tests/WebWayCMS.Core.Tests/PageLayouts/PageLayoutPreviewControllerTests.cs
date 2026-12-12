using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

using NUnit.Framework;

using WebWayCMS.Controllers;
using WebWayCMS.Data.Models;
using WebWayCMS.Pages;

namespace WebWayCMS.Core.Tests.PageLayouts;

[TestFixture]
public class PageLayoutPreviewControllerTests
{
    private static PageLayoutPreviewController Build(object? stashed)
    {
        var http = new DefaultHttpContext();
        if (stashed != null)
            http.Items[PreviewConstants.LayoutPreviewItemKey] = stashed;
        return new PageLayoutPreviewController { ControllerContext = new ControllerContext { HttpContext = http } };
    }

    [Test]
    public void Index_StashedLayout_RendersThePlaceholderInItsFile()
    {
        var nodeId = Guid.NewGuid();
        var layout = new PageLayoutDTO { ViewName = "_LayoutAdmin", Version = new ContentVersion { NodeId = nodeId, Title = "Admin" } };
        var controller = Build(layout);

        var result = (ViewResult)controller.Index();

        Assert.Multiple(() =>
        {
            Assert.That(result.ViewName, Is.EqualTo("~/Views/PageLayoutPreview/Index.cshtml"));
            Assert.That(result.Model, Is.SameAs(layout));
            Assert.That(result.ViewData["Title"], Is.EqualTo("Admin"));
            Assert.That(controller.HttpContext.Items[ResolvedPageLayout.ItemKey], Is.EqualTo(new ResolvedPageLayout(nodeId, "_LayoutAdmin")));
            Assert.That(controller.HttpContext.Items[CmsLayoutPageActivator.PendingLayoutItemKey], Is.EqualTo("/Views/Shared/_LayoutAdmin.cshtml"));
        });
    }

    [Test]
    public void Index_NothingStashedOrNoFile_IsNotFound()
    {
        Assert.Multiple(() =>
        {
            Assert.That(Build(null).Index(), Is.InstanceOf<NotFoundResult>());
            Assert.That(Build("not a layout").Index(), Is.InstanceOf<NotFoundResult>());
            Assert.That(Build(new PageLayoutDTO { ViewName = " " }).Index(), Is.InstanceOf<NotFoundResult>());
        });
    }
}
