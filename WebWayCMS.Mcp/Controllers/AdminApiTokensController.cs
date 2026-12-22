using System.Security.Claims;

using Microsoft.AspNetCore.Mvc;

using WebWayCMS.Accounts;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Data.Services.Users;
using WebWayCMS.Services.Permissions;

namespace WebWayCMS.Controllers.Admin;

/// <summary>
/// Every user's MCP personal access tokens, for an Admin to audit and revoke. Users issue and revoke
/// their own on Identity → Manage → API tokens.
/// </summary>
[RequirePermission(AccountsPermissions.ManageUsers)]
[Route("wadmin/apitokens")]
[AdminHostOnly]
public class AdminApiTokensController : Controller
{
    private const string ViewPath = "~/Views/AdminApiTokens/Index.cshtml";

    /// <summary>The <c>ViewData</c> key of the site names (by id) the viewer may see.</summary>
    internal const string SiteNamesKey = "SiteNames";

    private readonly IApiTokenService _tokens;
    private readonly ISiteService? _sites;
    private readonly ISiteGrantService? _grants;

    public AdminApiTokensController(IApiTokenService tokens, ISiteService? sites = null, ISiteGrantService? grants = null)
    {
        _tokens = tokens ?? throw new ArgumentNullException(nameof(tokens));
        _sites = sites;
        _grants = grants;
    }

    [HttpGet("")]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        ViewData[SiteNamesKey] = await SiteNamesAsync(ct);
        return View(ViewPath, await _tokens.ListAllAsync(ct));
    }

    private async Task<IReadOnlyDictionary<Guid, string>> SiteNamesAsync(CancellationToken ct)
    {
        if (_sites == null || _grants == null)
            return new Dictionary<Guid, string>();
        var sites = await _sites.ListAsync(ct);
        var visible = await _grants.VisibleSiteIdsAsync(
            User, sites.Select(s => s.Id).ToList(), id => sites.First(s => s.Id == id).TenantId, ct);
        return sites.Where(s => visible.Contains(s.Id)).ToDictionary(s => s.Id, s => s.Name);
    }

    [HttpPost("{id:guid}/revoke")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Revoke(Guid id, CancellationToken ct)
    {
        var actingUserId = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? string.Empty;
        var (success, error) = await _tokens.RevokeAsync(id, actingUserId, actingIsAdmin: true, ct);
        TempData.Flash(success, success ? "The token was revoked." : error);
        return RedirectToAction(nameof(Index));
    }
}
