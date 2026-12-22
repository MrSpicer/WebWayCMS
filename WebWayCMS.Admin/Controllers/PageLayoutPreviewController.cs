using Microsoft.AspNetCore.Mvc;

using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Permissions;
using WebWayCMS.Pages;
using WebWayCMS.Services.Permissions;

namespace WebWayCMS.Controllers;

/// <summary>
/// Renders a page layout on its own: a placeholder body in the layout's file, its layout zones showing the layout's
/// content. Reached only through <c>/_preview/{layoutNodeId}</c> (and a history entry's preview), which the route
/// transformer resolves for an Admin/Editor and marks as a draft (or snapshot) read, stashing the layout version in
/// <see cref="PreviewConstants.LayoutPreviewItemKey"/>; there is no route to it otherwise. Its name is
/// <see cref="PreviewConstants.LayoutPreviewController"/>.
/// </summary>
[RequirePermission(KernelPermissions.UseAdmin)]
public sealed class PageLayoutPreviewController : Controller
{
    public IActionResult Index()
    {
        if (HttpContext.Items[PreviewConstants.LayoutPreviewItemKey] is not PageLayoutDTO layout || string.IsNullOrWhiteSpace(layout.ViewName))
            return NotFound();

        var resolved = new ResolvedPageLayout(layout.Version.NodeId, layout.ViewName);
        HttpContext.Items[ResolvedPageLayout.ItemKey] = resolved;
        CmsLayoutPageActivator.Mark(HttpContext, resolved.ViewPath);

        ViewData["Title"] = layout.Version.Title;
        return View("~/Views/PageLayoutPreview/Index.cshtml", layout);
    }
}
