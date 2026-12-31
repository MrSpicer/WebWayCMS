using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;

namespace WebWayCMS.Data.Services.Sites;

/// <summary>
/// One snapshot of every site, loaded on its own scope and kept for <see cref="TimeToLive"/> or until
/// <see cref="Invalidate"/>. The load is plain synchronous queries, because the current site is read from inside the
/// query filter's parameter evaluation, and it never recurses: the site tables have no query filter. A snapshot without
/// a default site is not kept, so the site the boot step creates is seen. A failed reload keeps the last good snapshot.
/// What a load logs reaches the log sink, which asks this registry for the tenant to tag it with: a call made by the load
/// itself is answered from the last snapshot (or <see cref="Snapshot.Empty"/>), never by another load.
/// </summary>
public sealed class SiteRegistry : ISiteRegistry
{
    /// <summary>How long a change another process made can go unseen when nothing invalidates this one.</summary>
    public static readonly TimeSpan TimeToLive = TimeSpan.FromSeconds(60);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly TimeProvider _time;
    private readonly object _gate = new();
    private volatile Snapshot? _snapshot;
    private long _generation;

    /// <summary>A load is running (guarded by <see cref="_gate"/>, so only the loading thread ever reads it as true).</summary>
    private bool _loading;

    private sealed record Snapshot(
        Guid? DefaultSiteId,
        IReadOnlyList<Guid> SiteIds,
        IReadOnlyDictionary<Guid, IReadOnlyList<SiteCultureInfo>> Cultures,
        IReadOnlyDictionary<string, SiteHostnameInfo> Hostnames,
        bool UsesHostnameKinds,
        Guid? DefaultTenantId,
        IReadOnlyList<Guid> TenantIds,
        IReadOnlyDictionary<Guid, Guid> TenantOfSite,
        IReadOnlyDictionary<Guid, IReadOnlyList<SiteHostnameDTO>> SiteHostnames,
        IReadOnlyDictionary<Guid, SiteThemes> Themes,
        DateTimeOffset LoadedAt,
        long Generation)
    {
        /// <summary>No site is known (yet).</summary>
        public static readonly Snapshot Empty = new(
            null, [], new Dictionary<Guid, IReadOnlyList<SiteCultureInfo>>(), new Dictionary<string, SiteHostnameInfo>(), false,
            null, [], new Dictionary<Guid, Guid>(), new Dictionary<Guid, IReadOnlyList<SiteHostnameDTO>>(), new Dictionary<Guid, SiteThemes>(),
            DateTimeOffset.MinValue, 0);
    }

    public SiteRegistry(IServiceScopeFactory scopeFactory, TimeProvider? time = null)
    {
        _scopeFactory = scopeFactory ?? throw new ArgumentNullException(nameof(scopeFactory));
        _time = time ?? TimeProvider.System;
    }

    public Guid? DefaultSiteId => Current().DefaultSiteId;

    public IReadOnlyList<Guid> SiteIds => Current().SiteIds;

    public bool UsesHostnameKinds => Current().UsesHostnameKinds;

    public Guid? DefaultTenantId => Current().DefaultTenantId;

    public IReadOnlyList<Guid> TenantIds => Current().TenantIds;

    public Guid? TenantOfSite(Guid? siteId)
        => siteId is { } id && Current().TenantOfSite.TryGetValue(id, out var tenant) ? tenant : null;

    public IReadOnlyList<Guid> SiteIdsOfTenant(Guid tenantId)
    {
        var snapshot = Current();
        return snapshot.SiteIds.Where(id => snapshot.TenantOfSite.TryGetValue(id, out var t) && t == tenantId).ToList();
    }

    public IReadOnlyList<SiteCultureInfo> CulturesOf(Guid? siteId)
        => siteId is { } id && Current().Cultures.TryGetValue(id, out var cultures) ? cultures : [];

    public string? PrimaryHostname(Guid? siteId) => SiteHostnameChoice.Primary(HostnamesOf(siteId));

    public string? PublicHostname(Guid? siteId) => SiteHostnameChoice.Public(HostnamesOf(siteId));

    public string? AdminHostname(Guid? siteId) => SiteHostnameChoice.Admin(HostnamesOf(siteId));

    private IReadOnlyList<SiteHostnameDTO> HostnamesOf(Guid? siteId)
        => siteId is { } id && Current().SiteHostnames.TryGetValue(id, out var hostnames) ? hostnames : [];

    public SiteThemes? ThemesOf(Guid? siteId)
        => siteId is { } id && Current().Themes.TryGetValue(id, out var themes) ? themes : null;

    public SiteHostnameInfo? FindHostname(string hostname)
    {
        ArgumentNullException.ThrowIfNull(hostname);
        return Current().Hostnames.GetValueOrDefault(hostname);
    }

    public void Invalidate() => Interlocked.Increment(ref _generation);

    private Snapshot Current()
    {
        if (Fresh() is { } fresh)
            return fresh;

        lock (_gate)
        {
            if (Fresh() is { } loaded)
                return loaded;
            if (_loading)
                return _snapshot ?? Snapshot.Empty;

            _loading = true;
            try
            {
                return _snapshot = Load();
            }
            catch (Exception ex) when (_snapshot is { DefaultSiteId: not null })
            {
                Serilog.Log.ForContext<SiteRegistry>().Warning(ex, "Failed to reload the sites from the database; the last known ones are used.");
                return _snapshot;
            }
            finally
            {
                _loading = false;
            }
        }
    }

    private Snapshot? Fresh()
        => _snapshot is { DefaultSiteId: not null } snapshot
           && snapshot.Generation == Interlocked.Read(ref _generation)
           && _time.GetUtcNow() - snapshot.LoadedAt < TimeToLive
            ? snapshot
            : null;

    private Snapshot Load()
    {
        // Read before the queries: a change made while they run leaves the snapshot stale on arrival.
        var generation = Interlocked.Read(ref _generation);

        using var scope = _scopeFactory.CreateScope();
        var catalog = scope.ServiceProvider.GetService<CatalogDbContext>();
        var context = (DbContext?)catalog ?? scope.ServiceProvider.GetRequiredService<CmsDbContext>();
        var sites = context.Set<SiteDTO>().AsNoTracking()
            .OrderByDescending(s => s.IsDefault).ThenBy(s => s.Name).ThenBy(s => s.Id)
            .Select(s => new { s.Id, s.IsDefault, s.TenantId, s.PublicTheme, s.AdminTheme })
            .ToList();
        var tenants = catalog == null
            ? []
            : catalog.Tenants.AsNoTracking().Where(t => t.State == TenantState.Active)
                .OrderBy(t => t.CreatedUtc).ThenBy(t => t.Id)
                .Select(t => new { t.Id, t.IsDefault }).ToList();
        var cultures = context.Set<SiteCultureDTO>().AsNoTracking()
            .OrderByDescending(c => c.IsDefault).ThenBy(c => c.Order).ThenBy(c => c.Culture)
            .ToList();
        var hostnames = context.Set<SiteHostnameDTO>().AsNoTracking().ToList();

        return new Snapshot(
            sites.Where(s => s.IsDefault).Select(s => (Guid?)s.Id).FirstOrDefault(),
            sites.Select(s => s.Id).ToList(),
            cultures.GroupBy(c => c.SiteId).ToDictionary(
                g => g.Key,
                g => (IReadOnlyList<SiteCultureInfo>)g.Select(c => new SiteCultureInfo(c.Culture, c.IsDefault, c.Order, c.IsPublic)).ToList()),
            hostnames.ToDictionary(h => h.Hostname, h => new SiteHostnameInfo(h.SiteId, h.Kind), StringComparer.Ordinal),
            hostnames.Any(h => h.Kind != SiteHostnameKind.Both),
            tenants.Where(t => t.IsDefault).Select(t => (Guid?)t.Id).FirstOrDefault(),
            tenants.Select(t => t.Id).ToList(),
            sites.Where(s => s.TenantId != Guid.Empty).ToDictionary(s => s.Id, s => s.TenantId),
            hostnames.GroupBy(h => h.SiteId).ToDictionary(g => g.Key, g => (IReadOnlyList<SiteHostnameDTO>)g.ToList()),
            sites.ToDictionary(s => s.Id, s => new SiteThemes(s.PublicTheme, s.AdminTheme)),
            _time.GetUtcNow(),
            generation);
    }
}
