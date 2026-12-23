using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.ViewEngines;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Controllers;
using WebWayCMS.Data.Models;
using WebWayCMS.Pages;

namespace WebWayCMS.Core.Tests.PageLayouts;

[TestFixture]
public class PageControllerBaseLayoutTests
{
    private static GenericPageController Build(IPageLayoutResolver? resolver = null)
    {
        var http = new DefaultHttpContext();
        if (resolver != null)
            http.RequestServices = new ServiceCollection().AddSingleton(resolver).BuildServiceProvider();
        return new GenericPageController
        {
            ControllerContext = new ControllerContext { HttpContext = http },
            TempData = Substitute.For<ITempDataDictionary>()
        };
    }

    private static ActionExecutingContext Executing(Controller controller)
        => new(new ActionContext(controller.HttpContext, new RouteData(), new ActionDescriptor()),
            [], new Dictionary<string, object?>(), controller);

    private static ActionExecutionDelegate Next(Controller controller, Action? onRun = null)
        => () =>
        {
            onRun?.Invoke();
            return Task.FromResult(new ActionExecutedContext(
                new ActionContext(controller.HttpContext, new RouteData(), new ActionDescriptor()), [], controller));
        };

    [Test]
    public void OnActionExecutionAsync_NullArguments_Throw()
    {
        var controller = Build();
        Assert.Multiple(() =>
        {
            Assert.That(() => controller.OnActionExecutionAsync(null!, Next(controller)), Throws.ArgumentNullException);
            Assert.That(() => controller.OnActionExecutionAsync(Executing(controller), null!), Throws.ArgumentNullException);
        });
    }

    [Test]
    public async Task OnActionExecutionAsync_ResolvesThePagesLayout_AndTheViewRendersInIt()
    {
        var page = new PageDTO { Version = new ContentVersion { Node = new ContentNode { Id = Guid.NewGuid() } } };
        var config = new GenericPageConfiguration { PageLayoutNodeId = Guid.NewGuid() };
        var resolved = new ResolvedPageLayout(config.PageLayoutNodeId.Value, "_LayoutWide");
        var resolver = Substitute.For<IPageLayoutResolver>();
        resolver.ResolveForPageAsync(page, config, Arg.Any<CancellationToken>()).Returns(resolved);
        var controller = Build(resolver);
        controller.HttpContext.Items["CMS:PageData"] = page;
        controller.HttpContext.Items["CMS:PageConfig"] = config;
        var ran = false;

        await controller.OnActionExecutionAsync(Executing(controller), Next(controller, () => ran = true));
        await controller.Index();

        Assert.Multiple(() =>
        {
            Assert.That(ran, Is.True);
            Assert.That(controller.HttpContext.Items[ResolvedPageLayout.ItemKey], Is.SameAs(resolved));
            Assert.That(controller.HttpContext.Items[CmsLayoutPageActivator.PendingLayoutItemKey], Is.EqualTo("/Views/Shared/_LayoutWide.cshtml"));
        });
    }

    [Test]
    public async Task OnActionExecutionAsync_AlreadyResolvedNoLayoutOrNoResolver_LeavesTheViewAlone()
    {
        var resolver = Substitute.For<IPageLayoutResolver>();
        var noLayout = Build(resolver);
        await noLayout.OnActionExecutionAsync(Executing(noLayout), Next(noLayout));
        await noLayout.Index();

        var preset = new ResolvedPageLayout(Guid.NewGuid(), "_LayoutAdmin");
        var already = Build(resolver);
        already.HttpContext.Items[ResolvedPageLayout.ItemKey] = preset;
        await already.OnActionExecutionAsync(Executing(already), Next(already));

        var noResolver = Build();
        await noResolver.OnActionExecutionAsync(Executing(noResolver), Next(noResolver));
        await noResolver.Index();

        Assert.Multiple(() =>
        {
            Assert.That(noLayout.HttpContext.Items.ContainsKey(CmsLayoutPageActivator.PendingLayoutItemKey), Is.False);
            Assert.That(already.HttpContext.Items[ResolvedPageLayout.ItemKey], Is.SameAs(preset));
            Assert.That(noResolver.HttpContext.Items.ContainsKey(ResolvedPageLayout.ItemKey), Is.False);
            Assert.That(noResolver.HttpContext.Items.ContainsKey(CmsLayoutPageActivator.PendingLayoutItemKey), Is.False);
        });
        await resolver.Received(1).ResolveForPageAsync(Arg.Any<PageDTO?>(), Arg.Any<object?>(), Arg.Any<CancellationToken>());
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task View_LayoutFile_AppliesOnlyWhenThisHostHasIt(bool hasFile)
    {
        const string path = "/Views/Shared/_LayoutAdmin.cshtml";
        var views = Substitute.For<ICompositeViewEngine>();
        views.GetView(null, path, false).Returns(hasFile
            ? ViewEngineResult.Found(path, Substitute.For<IView>())
            : ViewEngineResult.NotFound(path, [path]));
        var controller = Build();
        controller.HttpContext.RequestServices = new ServiceCollection().AddSingleton(views).BuildServiceProvider();
        controller.HttpContext.Items[ResolvedPageLayout.ItemKey] = new ResolvedPageLayout(Guid.NewGuid(), "_LayoutAdmin");

        await controller.Index();

        Assert.That(controller.HttpContext.Items.ContainsKey(CmsLayoutPageActivator.PendingLayoutItemKey), Is.EqualTo(hasFile));
    }

    [Test]
    public async Task View_MissingStoredView_FallsBackToTheControllersDefaultView()
    {
        var views = Substitute.For<ICompositeViewEngine>();
        views.FindView(Arg.Any<ActionContext>(), "Gone", true)
            .Returns(ViewEngineResult.NotFound("Gone", ["/Views/GenericPage/Gone.cshtml"]));
        var controller = Build();
        controller.HttpContext.RequestServices = new ServiceCollection().AddSingleton(views).BuildServiceProvider();
        controller.HttpContext.Items["CMS:PageData"] = new PageDTO { ViewName = "Gone", Version = new ContentVersion { Node = new ContentNode { Id = Guid.NewGuid() } } };

        var result = (ViewResult)await controller.Index();

        Assert.That(result.ViewName, Is.Null);
    }

    [Test]
    public async Task View_ExistingStoredView_KeepsIt()
    {
        var views = Substitute.For<ICompositeViewEngine>();
        views.FindView(Arg.Any<ActionContext>(), "Custom", true)
            .Returns(ViewEngineResult.Found("Custom", Substitute.For<IView>()));
        var controller = Build();
        controller.HttpContext.RequestServices = new ServiceCollection().AddSingleton(views).BuildServiceProvider();
        controller.HttpContext.Items["CMS:PageData"] = new PageDTO { ViewName = "Custom", Version = new ContentVersion { Node = new ContentNode { Id = Guid.NewGuid() } } };

        var result = (ViewResult)await controller.Index();

        Assert.That(result.ViewName, Is.EqualTo("Custom"));
    }

    [Test]
    public async Task View_StoredViewWithoutViewEngine_KeepsIt()
    {
        var controller = Build();
        controller.HttpContext.RequestServices = new ServiceCollection().BuildServiceProvider();
        controller.HttpContext.Items["CMS:PageData"] = new PageDTO { ViewName = "Custom", Version = new ContentVersion { Node = new ContentNode { Id = Guid.NewGuid() } } };

        var result = (ViewResult)await controller.Index();

        Assert.That(result.ViewName, Is.EqualTo("Custom"));
    }


    [Test]
    public void View_MissingNamedViewWithNoPage_StillFallsBack()
    {
        var views = Substitute.For<ICompositeViewEngine>();
        views.FindView(Arg.Any<ActionContext>(), "Gone", true)
            .Returns(ViewEngineResult.NotFound("Gone", ["/Views/GenericPage/Gone.cshtml"]));
        var controller = Build();
        controller.HttpContext.RequestServices = new ServiceCollection().AddSingleton(views).BuildServiceProvider();

        var result = controller.View("Gone", null);

        Assert.That(result.ViewName, Is.Null);
    }


    [Test]
    public async Task View_UnresolvableViewEngine_KeepsTheStoredView()
    {
        var services = new ServiceCollection()
            .AddSingleton<ICompositeViewEngine>(_ => throw new InvalidOperationException("missing dependency"))
            .BuildServiceProvider();
        var controller = Build();
        controller.HttpContext.RequestServices = services;
        controller.HttpContext.Items["CMS:PageData"] = new PageDTO
        {
            ViewName = "Custom",
            Version = new ContentVersion { Node = new ContentNode { Id = Guid.NewGuid() } }
        };

        var result = (ViewResult)await controller.Index();

        Assert.That(result.ViewName, Is.EqualTo("Custom"));
    }

}
