using System.Security.Claims;

using Microsoft.AspNetCore.Mvc;

using WebWayCMS.Accounts;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Data.Services.Users;
using WebWayCMS.Services.Permissions;

namespace WebWayCMS.Controllers.Admin;

/// <summary>
/// Every user's personal access tokens, for an Admin to audit, limit to sites and revoke. Users issue and revoke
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

    /// <summary>The <c>ViewData</c> key of the sites the viewer may add to or take from a token; none when only one is installed.</summary>
    internal const string ChoosableSitesKey = "ChoosableSites";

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
        var sites = await InstalledSitesAsync(ct);
        ViewData[SiteNamesKey] = await SiteNamesAsync(sites, ct);
        ViewData[ChoosableSitesKey] = sites.Count > 1 ? await AdministeredSitesAsync(sites, ct) : [];
        return View(ViewPath, await _tokens.ListAllAsync(ct));
    }

    private async Task<IReadOnlyDictionary<Guid, string>> SiteNamesAsync(IReadOnlyList<SiteInfo> sites, CancellationToken ct)
    {
        if (sites.Count == 0)
            return new Dictionary<Guid, string>();
        var visible = await _grants!.VisibleSiteIdsAsync(
            User, sites.Select(s => s.Id).ToList(), id => sites.First(s => s.Id == id).TenantId, ct);
        return sites.Where(s => visible.Contains(s.Id)).ToDictionary(s => s.Id, s => s.Name);
    }

    /// <summary>
    /// Replaces the sites a token is limited to. The viewer adds and removes only sites they administer; the form posts the
    /// token's other sites back.
    /// </summary>
    [HttpPost("{id:guid}/sites")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Sites(Guid id, List<Guid> siteIds, CancellationToken ct)
    {
        var error = await RefuseSitesAsync(await _tokens.GetSiteIdsAsync(id, ct), siteIds, ct);
        if (error == null)
        {
            var actingUserId = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? string.Empty;
            (_, error) = await _tokens.SetSitesAsync(id, actingUserId, actingIsAdmin: true, siteIds, ct);
        }
        TempData.Flash(error == null, error ?? "The token's sites were saved.");
        return RedirectToAction(nameof(Index));
    }

    private async Task<string?> RefuseSitesAsync(IReadOnlyList<Guid> current, List<Guid> wanted, CancellationToken ct)
    {
        var changed = current.Except(wanted).Concat(wanted.Except(current)).ToList();
        if (changed.Count == 0)
            return null;
        var installed = await InstalledSitesAsync(ct);
        // No site is every site, so the first one takes the token away from all the others.
        if (current.Count == 0)
            changed.AddRange(installed.Select(s => s.Id));
        var administered = (await AdministeredSitesAsync(installed, ct)).Select(s => s.Id).ToHashSet();
        if (!changed.TrueForAll(administered.Contains))
            return "You can only change the sites you administer.";
        // No site is every site, so taking the last one away would open the sites of others too.
        return wanted.Count == 0 && !await _grants!.IsSystemAdminAsync(User, ct)
            ? "Only a system Admin can let a token work on every site. Revoke it instead."
            : null;
    }

    private async Task<IReadOnlyList<SiteInfo>> InstalledSitesAsync(CancellationToken ct)
        => _sites == null || _grants == null ? [] : await _sites.ListAsync(ct);

    private async Task<IReadOnlyList<SiteInfo>> AdministeredSitesAsync(IReadOnlyList<SiteInfo> sites, CancellationToken ct)
    {
        var administered = new List<SiteInfo>();
        foreach (var site in sites)
        {
            if (await _grants!.IsSiteAdminAsync(User, site.Id, site.TenantId, ct))
                administered.Add(site);
        }
        return administered;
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
