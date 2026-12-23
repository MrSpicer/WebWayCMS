using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.ViewEngines;
using Microsoft.Extensions.DependencyInjection;

using WebWayCMS.Data.Models;
using WebWayCMS.Pages;

namespace WebWayCMS.Controllers;

/// <summary>
/// Base class for dynamic page controllers. Provides typed access to the page
/// data and configuration stored in HttpContext.Items by <see cref="Routing.CMSRouteTransformer"/>.
/// Before the action runs it resolves the page's page layout (<see cref="IPageLayoutResolver"/>: the configuration's
/// choice, else the site default) into <see cref="ResolvedPageLayout.ItemKey"/>, and every <c>View(...)</c> it returns
/// renders in that layout (<see cref="CmsLayoutPageActivator"/>) unless the view assigns its own <c>Layout</c>. With no
/// page layout the view keeps its <c>_ViewStart</c> layout.
/// </summary>
/// <typeparam name="TConfig">The configuration model type.</typeparam>
public abstract class PageControllerBase<TConfig> : Controller where TConfig : class, new()
{
    /// <summary>
    /// Gets the current page data stored by the route transformer.
    /// </summary>
    protected PageDTO? CurrentPage => HttpContext.Items["CMS:PageData"] as PageDTO;

    /// <summary>
    /// Gets the deserialized page configuration stored by the route transformer.
    /// </summary>
    protected TConfig PageConfig => HttpContext.Items["CMS:PageConfig"] as TConfig ?? new TConfig();

    /// <summary>The page layout resolved for this request, or null (the view keeps its <c>_ViewStart</c> layout).</summary>
    protected ResolvedPageLayout? CurrentPageLayout => HttpContext.Items[ResolvedPageLayout.ItemKey] as ResolvedPageLayout;

    /// <summary>
    /// The default action invoked by the dynamic route transformer.
    /// </summary>
    public abstract Task<IActionResult> Index();

    public override async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(next);

        var resolver = HttpContext.RequestServices?.GetService<IPageLayoutResolver>();
        if (resolver != null && !HttpContext.Items.ContainsKey(ResolvedPageLayout.ItemKey)
            && await resolver.ResolveForPageAsync(CurrentPage, HttpContext.Items["CMS:PageConfig"], HttpContext.RequestAborted) is { } layout)
            HttpContext.Items[ResolvedPageLayout.ItemKey] = layout;

        await base.OnActionExecutionAsync(context, next);
    }

    /// <summary>
    /// Every <c>View(...)</c> overload lands here: the view renders in the page's page layout, when it has one whose
    /// file this host has. The admin's layout file is not on a host without the admin, and a removed module takes its
    /// files along; such a page keeps its <c>_ViewStart</c> layout.
    /// </summary>
    public override ViewResult View(string? viewName, object? model)
    {
        if (CurrentPageLayout is { } layout && HasFile(layout.ViewPath))
            CmsLayoutPageActivator.Mark(HttpContext, layout.ViewPath);

        if (!string.IsNullOrWhiteSpace(viewName))
        {
            ICompositeViewEngine? views = null;
            try
            {
                views = HttpContext.RequestServices?.GetService<ICompositeViewEngine>();
            }
            catch (InvalidOperationException)
            {
            }
            if (views != null && !views.FindView(ControllerContext, viewName, isMainPage: true).Success)
            {
                Serilog.Log.ForContext(GetType()).Warning(
                    "The view '{ViewName}' for page {PageId} was not found; rendering the controller's default view.",
                    viewName, CurrentPage?.Version.NodeId);
                viewName = null;
            }
        }

        return base.View(viewName, model);
    }

    private bool HasFile(string viewPath)
        => HttpContext.RequestServices.GetService<ICompositeViewEngine>() is not { } views
           || views.GetView(executingFilePath: null, viewPath, isMainPage: false).Success;
}