using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.Permissions;
using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Data.Services.Variants;
using WebWayCMS.Models.PageHistory;
using WebWayCMS.Services.Permissions;

namespace WebWayCMS.Controllers.Admin;

/// <summary>
/// The page editor's page-set history: every publish of a page with all of its zone items, which an
/// admin can inspect, compare with the current drafts, preview, revert to (as drafts) or delete. Every action needs
/// <see cref="ContentPermissions.Restore"/> on the page (or page layout).
/// </summary>
[RequirePermission(KernelPermissions.UseAdmin)]
[Route("wadmin/contentzones/page/{pageNodeId:guid}/history")]
[AdminHostOnly]
public class AdminPageHistoryController : Controller
{
    private const string ViewRoot = "~/Views/AdminPageHistory/";

    private readonly IPageHistoryModel _model;
    private readonly IContentVariantScope? _variantScope;
    private readonly ISiteContext? _siteContext;
    private readonly IItemPermissions? _items;

    /// <param name="items">Decides the restore check; without it (a host with no permission rules) every action is refused.</param>
    public AdminPageHistoryController(
        IPageHistoryModel model, IContentVariantScope? variantScope = null, ISiteContext? siteContext = null, IItemPermissions? items = null)
    {
        _model = model ?? throw new ArgumentNullException(nameof(model));
        _variantScope = variantScope;
        _siteContext = siteContext;
        _items = items;
    }

    /// <summary>403 unless the user may restore the page whose history is asked for.</summary>
    public override async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(next);
        if (context.ActionArguments.TryGetValue("pageNodeId", out var value) && value is Guid pageNodeId
            && _items != null
            && await _items.AllowsAsync(User, ContentPermissions.Restore, pageNodeId, ct: HttpContext.RequestAborted))
        {
            await next();
            return;
        }
        context.Result = Forbid();
    }

    [HttpGet("")]
    public async Task<IActionResult> Index(
        Guid pageNodeId, int skip = 0, int take = IPageHistoryService.DefaultPageSize, CancellationToken ct = default)
    {
        var vm = await _model.GetIndexAsync(pageNodeId, skip, take, ct);
        return vm == null ? NotFound() : View(ViewRoot + "Index.cshtml", vm);
    }

    [HttpGet("{entryId:guid}")]
    public async Task<IActionResult> Entry(Guid pageNodeId, Guid entryId, CancellationToken ct)
    {
        var vm = await _model.GetEntryAsync(pageNodeId, entryId, ct);
        return vm == null ? NotFound() : View(ViewRoot + "Entry.cshtml", vm);
    }

    [HttpGet("{entryId:guid}/compare")]
    public async Task<IActionResult> Compare(Guid pageNodeId, Guid entryId, CancellationToken ct)
    {
        var vm = await _model.GetCompareAsync(pageNodeId, entryId, ct);
        return vm == null ? NotFound() : View(ViewRoot + "Compare.cshtml", vm);
    }

    /// <summary>The entry rendered in a frame (<c>/_preview/{page}/history/{entry}</c>) under a banner.</summary>
    [HttpGet("{entryId:guid}/preview")]
    public async Task<IActionResult> Preview(Guid pageNodeId, Guid entryId, CancellationToken ct)
    {
        var vm = await _model.GetEntryAsync(pageNodeId, entryId, ct);
        return vm == null ? NotFound() : View(ViewRoot + "Preview.cshtml", vm);
    }

    /// <summary>
    /// Reverts the page and its zone items to the entry as drafts, then returns to the page editor to
    /// review and publish. A stale or failed revert goes back to the comparison, re-read.
    /// </summary>
    [HttpPost("{entryId:guid}/revert")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Revert(Guid pageNodeId, Guid entryId, [FromForm] string? stateToken, CancellationToken ct)
    {
        var (success, error) = await _model.RevertAsync(pageNodeId, entryId, stateToken ?? string.Empty, ct);
        if (!success)
        {
            TempData.FlashError(error);
            return RedirectToVariant(nameof(Compare), new { pageNodeId, entryId });
        }

        TempData.FlashSuccess("The page was reverted as a draft. Review it, then publish to make it live.");
        return RedirectToVariant("PageZones", "AdminContentZone", new { pageNodeId });
    }

    /// <summary>Deletes the history entry only; the versions it captured are kept.</summary>
    [HttpPost("{entryId:guid}/delete")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(Guid pageNodeId, Guid entryId, CancellationToken ct)
    {
        if (await _model.DeleteAsync(pageNodeId, entryId, ct))
            TempData.FlashSuccess("History entry deleted.");
        else
            TempData.FlashError("History entry not found.");

        return RedirectToVariant(nameof(Index), new { pageNodeId });
    }

    /// <summary>Redirects keeping the history's segment, and the culture query when the posted culture differs from the cookie.</summary>
    private IActionResult RedirectToVariant(string action, object routeValues)
    {
        var values = VariantRouteValues(routeValues);
        return RedirectToAction(action, values);
    }

    private IActionResult RedirectToVariant(string action, string controller, object routeValues)
    {
        var values = VariantRouteValues(routeValues);
        return RedirectToAction(action, controller, values);
    }

    private Microsoft.AspNetCore.Routing.RouteValueDictionary VariantRouteValues(object routeValues)
    {
        var variant = _variantScope?.Current ?? ContentVariant.Default;
        var values = new Microsoft.AspNetCore.Routing.RouteValueDictionary(routeValues);
        if (variant.Segment.Length > 0)
            values[WebWayCMS.Admin.Variants.ContentVariantScopeFilter.SegmentKey] = variant.Segment;
        if (WebWayCMS.Admin.Variants.AdminCultureUrls.CultureOverride(HttpContext, _siteContext?.Cultures ?? []) is { } culture)
            values[WebWayCMS.Admin.Variants.ContentVariantScopeFilter.CultureKey] = culture;
        return values;
    }
}
