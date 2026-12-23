using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

using Serilog;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Lifecycle;
using WebWayCMS.Data.Services.Permissions;
using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Data.Services.Tenancy;

namespace WebWayCMS.Accounts.PersonalData;

/// <summary>
/// Checks a named permission for an actor on each of several sites: the actor's grants for each site build the subject
/// (with the request principal's token limit), and the site's own permission rules decide in a scope opened for that
/// site. A site whose tenant database can't be read refuses the check.
/// </summary>
public sealed class UserSitePermissionChecker : IUserSitePermissionChecker
{
    private readonly AccountsDbContext _context;
    private readonly IServiceScopeFactory _scopes;
    private readonly ISiteRegistry? _sites;
    private readonly IContentActorContext? _actors;
    private readonly ILogger _logger = Log.ForContext<UserSitePermissionChecker>();

    public UserSitePermissionChecker(
        AccountsDbContext context,
        IServiceScopeFactory scopes,
        ISiteRegistry? sites = null,
        IContentActorContext? actors = null)
    {
        _context = context ?? throw new ArgumentNullException(nameof(context));
        _scopes = scopes ?? throw new ArgumentNullException(nameof(scopes));
        _sites = sites;
        _actors = actors;
    }

    public async Task<bool> AllowsAsync(
        string actorId, string permission, IReadOnlyCollection<Guid> siteIds, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(actorId);
        ArgumentException.ThrowIfNullOrWhiteSpace(permission);
        ArgumentNullException.ThrowIfNull(siteIds);

        var grants = await _context.Set<SiteGrantDTO>().AsNoTracking().Where(g => g.UserId == actorId).ToListAsync(ct);
        var limit = _actors?.Current.Principal is { Identity.IsAuthenticated: true } principal
            ? PermissionSubject.From(principal).Limit
            : null;

        foreach (var siteId in siteIds.Distinct())
        {
            var tenantId = _sites?.TenantOfSite(siteId) ?? TenantDefaults.DefaultTenantId;
            var applying = grants.Where(g => g.Scope == SiteGrantScope.System
                || (g.Scope == SiteGrantScope.Tenant && g.ScopeId == tenantId)
                || (g.Scope == SiteGrantScope.Site && g.ScopeId == siteId)).ToList();
            var roles = applying.Select(g => g.RoleName).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var isSystemAdmin = applying.Any(g => g.Scope == SiteGrantScope.System && g.RoleName == UserProfileRules.AdminRole);
            var subject = new PermissionSubject(actorId, roles, true, isSystemAdmin) { Limit = limit };
            if (!subject.Permits(permission))
                return false;
            if (subject.HasAllRights)
                continue;

            using var site = new SiteScope().Use(siteId);
            using var scope = _scopes.CreateScope();
            var permissions = scope.ServiceProvider.GetService<IPermissionService>();
            if (permissions == null)
                return false;
            try
            {
                if (!(await permissions.CheckAsync(subject, new PermissionRequest(permission), ct)).Allowed)
                    return false;
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                _logger.Warning(ex, "Could not check permission {Permission} on site {SiteId}; refused.", permission, siteId);
                return false;
            }
        }
        return true;
    }
}
