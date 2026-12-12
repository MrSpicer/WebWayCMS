using Microsoft.AspNetCore.Http;

using WebWayCMS.Data.Models;

namespace WebWayCMS.Pages;

/// <summary>
/// Picks the page layout a request renders (both deployment modes, scoped). Reads go through the page layout store at
/// the request's read context, so a draft preview sees draft layouts and a history preview the captured one.
/// </summary>
public interface IPageLayoutResolver
{
    /// <summary>
    /// The layout of a CMS page: the one its configuration picks (<c>PageConfiguration.PageLayoutNodeId</c>) when it
    /// reads at the request's read context (published, or the draft in a preview), else the site's default page
    /// layout, else null (the view keeps its <c>_ViewStart</c> layout).
    /// </summary>
    Task<ResolvedPageLayout?> ResolveForPageAsync(PageDTO? page, object? configuration, CancellationToken ct = default);

    /// <summary>
    /// The page layout whose zones a layout zone in layout file <paramref name="viewName"/> shows: the request's own
    /// layout (<see cref="ResolvedPageLayout.ItemKey"/>) when it names that file, else the site default when it does,
    /// else the first page layout (oldest, then by id) naming the file — how a view that is not a CMS page (an admin
    /// screen, a code route, the error page) fills its layout's zones. Null when none names the file.
    /// </summary>
    Task<ResolvedPageLayout?> ResolveForFileAsync(HttpContext httpContext, string viewName, CancellationToken ct = default);
}
