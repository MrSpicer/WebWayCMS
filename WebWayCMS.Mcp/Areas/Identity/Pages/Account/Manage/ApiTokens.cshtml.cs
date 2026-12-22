#nullable enable

using System.Text.Json;

using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.Permissions;
using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Data.Services.Users;
using WebWayCMS.Hosting;
using WebWayCMS.Mcp;
using WebWayCMS.Services.Permissions;

namespace WebWayCMS.Presentation.Areas.Identity.Pages.Account.Manage
{
    /// <summary>
    /// Lets a user who may use MCP issue and revoke their own MCP personal access tokens; 404 on a rendering-only host,
    /// which has no token service (and no MCP).
    /// </summary>
    [RequirePermission(McpPermissions.Use)]
    public class ApiTokensModel : PageModel
    {
        /// <summary>The expiry choices offered on the create form, in days (0 = never).</summary>
        public static readonly int[] ExpiryDayOptions = [0, 30, 90, 365];

        /// <summary>The access choices on the create form.</summary>
        public const string FullAccess = "full";
        public const string ReadOnlyAccess = "read";
        public const string CustomAccess = "custom";

        private const string UnknownSiteMessage = "Choose the token's sites from the list.";
        private const string UnknownPermissionMessage = "Choose the token's permissions from the list.";

        private readonly UserManager<IdentityUser> _userManager;
        private readonly IConfiguration _configuration;

        public ApiTokensModel(UserManager<IdentityUser> userManager, IConfiguration configuration)
        {
            _userManager = userManager ?? throw new ArgumentNullException(nameof(userManager));
            _configuration = configuration ?? throw new ArgumentNullException(nameof(configuration));
        }

        public IReadOnlyList<ApiTokenDTO> Tokens { get; private set; } = [];

        /// <summary>The sites the user may limit a token to: those they are an Admin of. Shown when there are several.</summary>
        public IReadOnlyList<SiteInfo> Sites { get; private set; } = [];

        /// <summary>The sites each token of <see cref="Tokens"/> is limited to; empty for every site.</summary>
        public IReadOnlyDictionary<Guid, IReadOnlyList<Guid>> TokenSites { get; private set; } = new Dictionary<Guid, IReadOnlyList<Guid>>();

        /// <summary>The sites ticked on the form; none is every site.</summary>
        [BindProperty]
        public List<Guid> SiteIds { get; set; } = [];

        /// <summary>The plaintext of a token just created; shown once, never stored.</summary>
        public string? NewToken { get; private set; }

        /// <summary>The name of the token just created.</summary>
        public string? NewTokenName { get; private set; }

        /// <summary>A ready-to-paste <c>.mcp.json</c> for <see cref="NewToken"/>.</summary>
        public string? McpJsonSnippet { get; private set; }

        [BindProperty]
        public string? Name { get; set; }

        [BindProperty]
        public int ExpiresInDays { get; set; } = 90;

        /// <summary>Full access, read only or the custom <see cref="Permissions"/>.</summary>
        [BindProperty]
        public string Access { get; set; } = FullAccess;

        /// <summary>The permissions ticked for a custom token.</summary>
        [BindProperty]
        public List<string> Permissions { get; set; } = [];

        /// <summary>The permissions a custom token may be limited to: the catalogue's, content actions first.</summary>
        public IReadOnlyList<PermissionDefinition> Choices
            => HttpContext.RequestServices.GetService<IPermissionCatalogue>()?.Permissions
                .OrderBy(p => p.Kind).ToList() ?? [];

        [TempData]
        public string? StatusMessage { get; set; }

        [TempData]
        public string? ErrorMessage { get; set; }

        public async Task<IActionResult> OnGetAsync(CancellationToken ct)
        {
            var tokens = TokenService;
            if (tokens == null) return NotFound();

            var userId = _userManager.GetUserId(User);
            if (userId == null) return NotFound();

            await LoadAsync(tokens, userId, ct);
            return Page();
        }

        public async Task<IActionResult> OnPostCreateAsync(CancellationToken ct)
        {
            var tokens = TokenService;
            if (tokens == null) return NotFound();

            var userId = _userManager.GetUserId(User);
            if (userId == null) return NotFound();

            // Anything off the list (a tampered or stale form) is refused, never read as "never expires".
            if (!ExpiryDayOptions.Contains(ExpiresInDays))
            {
                ErrorMessage = "Choose an expiry from the list.";
                return RedirectToPage();
            }

            DateTime? expires = ExpiresInDays > 0 ? DateTime.UtcNow.AddDays(ExpiresInDays) : null;

            if (await RefusedSitesAsync([], ct))
            {
                ErrorMessage = UnknownSiteMessage;
                return RedirectToPage();
            }

            IReadOnlyCollection<string>? permissions;
            switch (Access)
            {
                case FullAccess:
                    permissions = null;
                    break;
                case ReadOnlyAccess:
                    permissions = ApiTokenRules.ReadOnlyPermissions;
                    break;
                case CustomAccess:
                    var known = Choices.Select(p => p.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
                    if (!Permissions.TrueForAll(known.Contains))
                    {
                        ErrorMessage = UnknownPermissionMessage;
                        return RedirectToPage();
                    }
                    permissions = Permissions;
                    break;
                default:
                    ErrorMessage = UnknownPermissionMessage;
                    return RedirectToPage();
            }

            var result = await tokens.CreateAsync(userId, Name ?? string.Empty, expires, SiteIds, permissions, ct);
            if (!result.Success)
            {
                ErrorMessage = result.ErrorMessage;
                return RedirectToPage();
            }

            // Rendered straight from this POST (no redirect), so the plaintext never goes through TempData;
            // the success message is the new-token box itself (a [TempData] StatusMessage set here would
            // never be read and would flash again on the next visit). no-store keeps the plaintext out of
            // the browser's cache and history.
            Response.Headers.CacheControl = "no-store";
            NewToken = result.PlainToken;
            NewTokenName = result.Token!.Name;
            McpJsonSnippet = BuildMcpJson(result.PlainToken!);
            Name = null;
            await LoadAsync(tokens, userId, ct);
            return Page();
        }

        /// <summary>Replaces the sites one of the user's own tokens is limited to.</summary>
        public async Task<IActionResult> OnPostSitesAsync(Guid id, CancellationToken ct)
        {
            var tokens = TokenService;
            if (tokens == null) return NotFound();

            var userId = _userManager.GetUserId(User);
            if (userId == null) return NotFound();

            // Sites the token has that the user can't choose are posted back, so saving never drops one unseen.
            var current = await tokens.GetSiteIdsAsync(id, ct);
            if (await RefusedSitesAsync(current, ct))
            {
                ErrorMessage = UnknownSiteMessage;
                return RedirectToPage();
            }

            var (success, error) = await tokens.SetSitesAsync(id, userId, actingIsAdmin: false, SiteIds, ct);
            if (success) StatusMessage = "The token's sites were saved.";
            else ErrorMessage = error;
            return RedirectToPage();
        }

        private async Task LoadAsync(IApiTokenService tokens, string userId, CancellationToken ct)
        {
            Tokens = await tokens.ListForUserAsync(userId, ct);
            Sites = await AdministeredSitesAsync(ct);
            var sites = new Dictionary<Guid, IReadOnlyList<Guid>>();
            foreach (var token in Tokens)
                sites[token.Id] = await tokens.GetSiteIdsAsync(token.Id, ct);
            TokenSites = sites;
        }

        /// <summary>Whether the form names a site that is neither the user's to choose nor one of <paramref name="current"/>.</summary>
        private async Task<bool> RefusedSitesAsync(IReadOnlyCollection<Guid> current, CancellationToken ct)
        {
            if (SiteIds.Count == 0) return false;
            var allowed = (await AdministeredSitesAsync(ct)).Select(s => s.Id).Concat(current).ToHashSet();
            return !SiteIds.TrueForAll(allowed.Contains);
        }

        private async Task<IReadOnlyList<SiteInfo>> AdministeredSitesAsync(CancellationToken ct)
        {
            var services = HttpContext.RequestServices;
            if (services.GetService<ISiteService>() is not { } sites || services.GetService<ISiteGrantService>() is not { } grants)
                return [];

            var administered = new List<SiteInfo>();
            foreach (var site in await sites.ListAsync(ct))
            {
                if (await grants.IsSiteAdminAsync(User, site.Id, site.TenantId, ct))
                    administered.Add(site);
            }
            return administered;
        }

        public async Task<IActionResult> OnPostRevokeAsync(Guid id, CancellationToken ct)
        {
            var tokens = TokenService;
            if (tokens == null) return NotFound();

            var userId = _userManager.GetUserId(User);
            if (userId == null) return NotFound();

            // Own tokens only here; an Admin revokes other users' tokens at /wadmin/apitokens.
            var (success, error) = await tokens.RevokeAsync(id, userId, actingIsAdmin: false, ct);
            if (success) StatusMessage = "The token was revoked.";
            else ErrorMessage = error;
            return RedirectToPage();
        }

        /// <summary>Registered in admin mode only.</summary>
        private IApiTokenService? TokenService => HttpContext.RequestServices.GetService<IApiTokenService>();

        private string BuildMcpJson(string token)
        {
            var path = _configuration["Mcp:Path"];
            var url = HttpContext.RequestServices.GetRequiredService<IPublicUrlBuilder>()
                .Absolute(string.IsNullOrEmpty(path) ? "/mcp" : path);
            var config = new Dictionary<string, object>
            {
                ["mcpServers"] = new Dictionary<string, object>
                {
                    ["webwaycms"] = new Dictionary<string, object>
                    {
                        ["type"] = "http",
                        ["url"] = url,
                        ["headers"] = new Dictionary<string, string> { ["Authorization"] = $"Bearer {token}" },
                    },
                },
            };
            return JsonSerializer.Serialize(config, new JsonSerializerOptions { WriteIndented = true });
        }
    }
}
