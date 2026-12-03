using Microsoft.AspNetCore.Http;

namespace WebWayCMS.Pages;

/// <summary>
/// Builds the <c>&lt;head&gt;</c> tags of a request from the CMS page the route transformer resolved (its title and
/// its <see cref="Controllers.PageConfiguration"/> fields, when its configuration derives from that base).
/// </summary>
public interface IPageHeadBuilder
{
    /// <summary>
    /// The head of <paramref name="httpContext"/>'s request. <paramref name="viewTitle"/> is the view's
    /// <c>ViewData["Title"]</c>: the title when no SEO title is set (and the only value off a CMS page).
    /// </summary>
    Task<PageHead> BuildAsync(HttpContext httpContext, string? viewTitle, CancellationToken ct = default);
}
