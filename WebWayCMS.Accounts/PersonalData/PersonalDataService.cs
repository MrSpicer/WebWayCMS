using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

using Serilog;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Data.Services.Tenancy;
using WebWayCMS.Data.Services.Users;
using WebWayCMS.PersonalData;

namespace WebWayCMS.Accounts.PersonalData;

/// <summary>
/// The default <see cref="IPersonalDataService"/>: runs every registered contributor in the catalog and in every tenant
/// database. An erasure is split per database (one transaction each), locks the account at once and leaves the catalog,
/// with the Identity user, for last; a tenant that can't be reached leaves a pending erasure the retry service finishes.
/// </summary>
public sealed class PersonalDataService : IPersonalDataService
{
    public const string PendingMessage = "Some tenant databases could not be reached; the erasure will be retried.";

    private readonly IServiceScopeFactory _scopes;
    private readonly AccountsDbContext _context;
    private readonly UserManager<IdentityUser> _users;
    private readonly IReadOnlyList<IUserCredentialSource> _credentials;
    private readonly IUserSitePermissionChecker _sitePermissions;
    private readonly ISiteRegistry? _sites;
    private readonly CatalogDbContext? _catalog;
    private readonly ISiteContext? _siteContext;
    private readonly TimeProvider _time;
    private readonly ILogger _logger = Log.ForContext<PersonalDataService>();

    public PersonalDataService(
        IServiceScopeFactory scopes,
        AccountsDbContext context,
        UserManager<IdentityUser> users,
        IEnumerable<IUserCredentialSource> credentials,
        IUserSitePermissionChecker sitePermissions,
        ISiteRegistry? sites = null,
        CatalogDbContext? catalog = null,
        ISiteContext? siteContext = null,
        TimeProvider? time = null)
    {
        _scopes = scopes ?? throw new ArgumentNullException(nameof(scopes));
        _context = context ?? throw new ArgumentNullException(nameof(context));
        _users = users ?? throw new ArgumentNullException(nameof(users));
        _credentials = (credentials ?? throw new ArgumentNullException(nameof(credentials))).ToList();
        _sitePermissions = sitePermissions ?? throw new ArgumentNullException(nameof(sitePermissions));
        _sites = sites;
        _catalog = catalog;
        _siteContext = siteContext;
        _time = time ?? TimeProvider.System;
    }

    public async Task<PersonalDataExport?> ExportAsync(string userId, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userId);
        if (await _users.FindByIdAsync(userId) == null)
            return null;

        var catalog = new Dictionary<string, object?>(StringComparer.Ordinal);
        await RunCatalogAsync(async contributor =>
        {
            if (await contributor.ExportAsync(userId, ct) is { } data)
                catalog[contributor.SectionName] = data;
        }, ct);

        var tenants = new List<PersonalDataTenantExport>();
        foreach (var tenantId in await TenantIdsAsync(ct))
        {
            var sections = new Dictionary<string, object?>(StringComparer.Ordinal);
            try
            {
                await RunTenantContributorsAsync(tenantId, async contributor =>
                {
                    if (await contributor.ExportAsync(userId, ct) is { } data)
                        sections[contributor.SectionName] = data;
                }, ct);
                tenants.Add(new PersonalDataTenantExport(tenantId, sections));
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                _logger.Warning(ex, "Personal data export could not read tenant {TenantId}.", tenantId);
                tenants.Add(new PersonalDataTenantExport(tenantId, new Dictionary<string, object?>(), "The tenant database could not be read."));
            }
        }

        _logger.Information("Personal data exported for user {UserId}.", userId);
        return new PersonalDataExport(userId, _time.GetUtcNow().UtcDateTime, catalog, tenants);
    }

    public async Task<PersonalDataEraseResult> EraseAsync(string userId, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userId);
        var now = _time.GetUtcNow().UtcDateTime;

        // 1. Record the erasure before anything changes, so a crash at any point is picked up again.
        var pending = await _context.Set<PendingErasureDTO>().FirstOrDefaultAsync(p => p.UserId == userId, ct);
        if (pending == null)
        {
            pending = new PendingErasureDTO { UserId = userId, RequestedUtc = now };
            _context.Set<PendingErasureDTO>().Add(pending);
            await _context.SaveChangesAsync(ct);
        }

        // 2. Lock the account at once, rotate its security stamp and revoke its credentials.
        var user = await _users.FindByIdAsync(userId);
        if (user != null)
        {
            user.LockoutEnabled = true;
            user.LockoutEnd = UserAdminService.IndefiniteLockoutEnd;
            user.SecurityStamp = Guid.NewGuid().ToString("N");
            await _context.SaveChangesAsync(ct);
            foreach (var source in _credentials)
                await source.RevokeAllAsync(userId, ct);
        }

        // 3. Erase every tenant database, one transaction each. An unreachable tenant leaves the erasure pending.
        var pendingTenants = new List<Guid>();
        foreach (var tenantId in await TenantIdsAsync(ct))
        {
            try
            {
                await RunTenantTransactionAsync(tenantId, contributor => contributor.EraseAsync(userId, ct), ct);
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                _logger.Warning(ex, "Personal data erasure could not erase tenant {TenantId}.", tenantId);
                pendingTenants.Add(tenantId);
            }
        }
        if (pendingTenants.Count > 0)
        {
            await MarkAttemptAsync(userId, now, ct);
            return PersonalDataEraseResult.Incomplete(pendingTenants, PendingMessage);
        }

        // 4. The catalog, with the Identity user, goes last.
        try
        {
            _context.ChangeTracker.Clear();
            var references = await _context.Set<UserProfileDTO>()
                .Where(p => p.InvitedBy == userId || p.DeletedBy == userId).ToListAsync(ct);
            foreach (var profile in references)
            {
                if (profile.InvitedBy == userId)
                    profile.InvitedBy = null;
                if (profile.DeletedBy == userId)
                    profile.DeletedBy = null;
            }
            await _context.SaveChangesAsync(ct);

            await RunCatalogAsync(contributor => contributor.EraseAsync(userId, ct), ct);

            _context.ChangeTracker.Clear();
            var row = await _context.Set<IdentityUser>().FirstOrDefaultAsync(u => u.Id == userId, ct);
            if (row != null)
                _context.Set<IdentityUser>().Remove(row);
            var pendingRow = await _context.Set<PendingErasureDTO>().FirstOrDefaultAsync(p => p.UserId == userId, ct);
            if (pendingRow != null)
                _context.Set<PendingErasureDTO>().Remove(pendingRow);
            await _context.SaveChangesAsync(ct);

            _logger.Information("Personal data erased for user {UserId}.", userId);
            return PersonalDataEraseResult.Ok();
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            _logger.Error(ex, "Personal data erasure failed in the catalog for user {UserId}; it will be retried.", userId);
            await MarkAttemptAsync(userId, now, ct);
            return PersonalDataEraseResult.Failed("The erasure could not finish; it will be retried.");
        }
    }

    public async Task<int> RetryPendingAsync(CancellationToken ct = default)
    {
        using var site = new SiteScope().UseNoSite();
        _context.ChangeTracker.Clear();
        var ids = await _context.Set<PendingErasureDTO>().AsNoTracking()
            .OrderBy(p => p.RequestedUtc).ThenBy(p => p.UserId)
            .Select(p => p.UserId).ToListAsync(ct);
        var done = 0;
        foreach (var id in ids)
        {
            try
            {
                var result = await EraseAsync(id, ct);
                if (result.Success)
                    done++;
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                _logger.Warning(ex, "Retrying the personal data erasure of user {UserId} failed.", id);
            }
        }
        return done;
    }

    public async Task<IReadOnlyList<PersonalDataScheduledPublish>> ListScheduledPublishesAsync(
        string userId, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(userId))
            return [];

        var list = new List<PersonalDataScheduledPublish>();
        foreach (var tenantId in await TenantIdsAsync(ct))
        {
            try
            {
                await RunTenantReadAsync(tenantId, async scope =>
                {
                    foreach (var source in scope.ServiceProvider.GetServices<IPersonalDataScheduleSource>())
                        list.AddRange((await source.ListScheduledPublishesAsync(userId, ct)).Select(s => s with { TenantId = tenantId }));
                }, ct);
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                _logger.Warning(ex, "Could not list the scheduled publishes of user {UserId} in tenant {TenantId}.", userId, tenantId);
            }
        }
        return list;
    }

    public Task<bool> CanExportAsync(string actorId, string userId, CancellationToken ct = default)
        => AllowsOnSpannedSitesAsync(actorId, userId, AccountsPermissions.ExportUserData, ct);

    public Task<bool> CanPurgeAsync(string actorId, string userId, CancellationToken ct = default)
        => AllowsOnSpannedSitesAsync(actorId, userId, AccountsPermissions.PurgeUserData, ct);

    // ─── helpers ──────────────────────────────────────────────────────────────

    private async Task<bool> AllowsOnSpannedSitesAsync(
        string actorId, string userId, string permission, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(actorId);
        ArgumentException.ThrowIfNullOrWhiteSpace(userId);
        var sites = await SpannedSitesAsync(userId, ct);
        return sites.Count > 0 && await _sitePermissions.AllowsAsync(actorId, permission, sites, ct);
    }

    /// <summary>
    /// The sites the user's data spans: the current site, every site their grants reach (all for a system grant), and those
    /// each tenant's contributors name. A tenant that can't be read counts with all its sites.
    /// </summary>
    private async Task<IReadOnlyList<Guid>> SpannedSitesAsync(string userId, CancellationToken ct)
    {
        var all = _sites?.SiteIds ?? [];
        var sites = new HashSet<Guid>();
        if (CurrentSiteId() is { } current)
            sites.Add(current);
        foreach (var grant in await _context.Set<SiteGrantDTO>().AsNoTracking().Where(g => g.UserId == userId).ToListAsync(ct))
        {
            if (grant.Scope == SiteGrantScope.System)
                sites.UnionWith(all);
            else if (grant.Scope == SiteGrantScope.Tenant && grant.ScopeId is { } tenant)
                sites.UnionWith(_sites?.SiteIdsOfTenant(tenant) ?? []);
            else if (grant.Scope == SiteGrantScope.Site && grant.ScopeId is { } site)
                sites.Add(site);
        }
        foreach (var tenantId in await TenantIdsAsync(ct))
        {
            var named = new HashSet<Guid?>();
            try
            {
                await RunTenantContributorsAsync(tenantId, async contributor => named.UnionWith(await contributor.SitesAsync(userId, ct)), ct);
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                _logger.Warning(ex, "Could not read which sites of tenant {TenantId} hold data of user {UserId}; counting all.", tenantId, userId);
                named.Add(null);
            }
            sites.UnionWith(named.OfType<Guid>());
            if (named.Contains(null))
                sites.UnionWith(_sites?.SiteIdsOfTenant(tenantId) ?? []);
        }
        return sites.ToList();
    }

    private Guid? CurrentSiteId()
    {
        try
        {
            return _siteContext?.SiteId;
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }

    private async Task<IReadOnlyList<Guid>> TenantIdsAsync(CancellationToken ct)
    {
        if (_catalog != null)
        {
            var ids = await _catalog.Tenants.AsNoTracking()
                .OrderByDescending(t => t.IsDefault).ThenBy(t => t.CreatedUtc).ThenBy(t => t.Id)
                .Select(t => t.Id).ToListAsync(ct);
            if (ids.Count > 0)
                return ids;
        }
        var fromRegistry = _sites?.TenantIds ?? [];
        return fromRegistry.Count > 0 ? fromRegistry : [TenantDefaults.DefaultTenantId];
    }

    private async Task RunCatalogAsync(Func<IPersonalDataContributor, Task> action, CancellationToken ct)
    {
        using var site = new SiteScope().UseNoSite();
        using var scope = _scopes.CreateScope();
        foreach (var contributor in scope.ServiceProvider.GetServices<IPersonalDataContributor>()
                     .Where(c => c.Store == PersonalDataStore.Catalog))
            await action(contributor);
    }

    private async Task RunTenantContributorsAsync(
        Guid tenantId, Func<IPersonalDataContributor, Task> action, CancellationToken ct)
    {
        using var tenant = TenantOverrideScope.Use(tenantId);
        using var site = new SiteScope().UseNoSite();
        using var scope = _scopes.CreateScope();
        foreach (var contributor in scope.ServiceProvider.GetServices<IPersonalDataContributor>()
                     .Where(c => c.Store == PersonalDataStore.Tenant))
            await action(contributor);
    }

    private async Task RunTenantReadAsync(Guid tenantId, Func<IServiceScope, Task> run, CancellationToken ct)
    {
        using var tenant = TenantOverrideScope.Use(tenantId);
        using var site = new SiteScope().UseNoSite();
        using var scope = _scopes.CreateScope();
        await run(scope);
    }

    private async Task RunTenantTransactionAsync(
        Guid tenantId, Func<IPersonalDataContributor, Task> action, CancellationToken ct)
    {
        using var tenant = TenantOverrideScope.Use(tenantId);
        using var site = new SiteScope().UseNoSite();
        using var scope = _scopes.CreateScope();
        var content = scope.ServiceProvider.GetRequiredService<CmsDbContext>();
        await using var transaction = await content.Database.BeginTransactionAsync(ct);
        foreach (var contributor in scope.ServiceProvider.GetServices<IPersonalDataContributor>()
                     .Where(c => c.Store == PersonalDataStore.Tenant))
            await action(contributor);
        await transaction.CommitAsync(ct);
    }

    private async Task MarkAttemptAsync(string userId, DateTime now, CancellationToken ct)
    {
        _context.ChangeTracker.Clear();
        var row = await _context.Set<PendingErasureDTO>().FirstOrDefaultAsync(p => p.UserId == userId, ct);
        if (row == null)
            return;
        row.LastAttemptUtc = now;
        await _context.SaveChangesAsync(ct);
    }
}
