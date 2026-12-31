using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Settings;
using WebWayCMS.Data.Services.Tenancy;

namespace WebWayCMS.Data.Services.Sites;

/// <summary>
/// The sites of an isolated host, read from the copies in the served tenants' own databases (it has no catalog). A
/// tenant whose database can't be read keeps its last known sites; one never read is tried again every
/// <see cref="RetryInterval"/>, and its sites are unknown until then. A disabled tenant's sites are known, but it is not in
/// <see cref="TenantIds"/>, so its hosts answer 503. A call made by a load itself (the log sink tags what
/// the load logs) is answered from the last snapshot, never by another load.
/// </summary>
public sealed class IsolatedSiteRegistry : ISiteRegistry
{
    /// <summary>How long a change can go unseen when nothing invalidates this registry.</summary>
    public static readonly TimeSpan TimeToLive = TimeSpan.FromSeconds(60);

    /// <summary>How soon a tenant that could not be read is tried again.</summary>
    public static readonly TimeSpan RetryInterval = TimeSpan.FromSeconds(5);

    private readonly IReadOnlyList<TenancyOptions.ServedTenant> _served;
    private readonly Func<string, CatalogDbContext> _open;
    private readonly TimeProvider _time;
    private readonly object _gate = new();
    private readonly Dictionary<Guid, Known> _known = new();
    private volatile Snapshot? _snapshot;
    private long _generation;

    /// <summary>A load is running (guarded by <see cref="_gate"/>, so only the loading thread ever reads it as true).</summary>
    private bool _loading;

    /// <summary>What a tenant's database said last: its sites, and whether the tenant is turned off.</summary>
    private sealed record Known(IReadOnlyList<SiteDTO> Sites, bool Disabled)
    {
        public static readonly Known Nothing = new([], false);
    }

    private sealed record Snapshot(
        IReadOnlyList<SiteDTO> Sites,
        IReadOnlyDictionary<Guid, SiteDTO> ById,
        IReadOnlyDictionary<string, SiteHostnameInfo> Hostnames,
        IReadOnlyList<Guid> TenantIds,
        DateTimeOffset StaleAt,
        long Generation)
    {
        /// <summary>No site is known (yet).</summary>
        public static readonly Snapshot Empty = new(
            [], new Dictionary<Guid, SiteDTO>(), new Dictionary<string, SiteHostnameInfo>(), [], DateTimeOffset.MinValue, 0);
    }

    public IsolatedSiteRegistry(IOptions<TenancyOptions> options)
        : this(options, null)
    {
    }

    internal IsolatedSiteRegistry(IOptions<TenancyOptions> options, Func<string, CatalogDbContext>? open, TimeProvider? time = null)
    {
        var tenancy = (options ?? throw new ArgumentNullException(nameof(options))).Value;
        _served = tenancy.Tenants;
        _open = open ?? (connection => new CatalogDbContext(new DbContextOptionsBuilder<CatalogDbContext>()
            .UseNpgsql(TenantConnectionPool.Limit(connection, tenancy.MaxPoolSize)).Options));
        _time = time ?? TimeProvider.System;
    }

    public Guid? DefaultSiteId => Current().Sites.Select(s => (Guid?)s.Id).FirstOrDefault();

    public IReadOnlyList<Guid> SiteIds => Current().Sites.Select(s => s.Id).ToList();

    public bool UsesHostnameKinds => Current().Hostnames.Values.Any(h => h.Kind != SiteHostnameKind.Both);

    public Guid? DefaultTenantId => Current().Sites.Select(s => (Guid?)s.TenantId).FirstOrDefault();

    public IReadOnlyList<Guid> TenantIds => Current().TenantIds;

    public Guid? TenantOfSite(Guid? siteId) => Find(siteId)?.TenantId;

    public IReadOnlyList<Guid> SiteIdsOfTenant(Guid tenantId)
        => Current().Sites.Where(s => s.TenantId == tenantId).Select(s => s.Id).ToList();

    public IReadOnlyList<SiteCultureInfo> CulturesOf(Guid? siteId)
        => (Find(siteId)?.Cultures ?? [])
            .OrderByDescending(c => c.IsDefault).ThenBy(c => c.Order).ThenBy(c => c.Culture, StringComparer.Ordinal)
            .Select(c => new SiteCultureInfo(c.Culture, c.IsDefault, c.Order, c.IsPublic)).ToList();

    public string? PrimaryHostname(Guid? siteId) => SiteHostnameChoice.Primary(Find(siteId)?.Hostnames ?? []);

    public string? PublicHostname(Guid? siteId) => SiteHostnameChoice.Public(Find(siteId)?.Hostnames ?? []);

    public string? AdminHostname(Guid? siteId) => SiteHostnameChoice.Admin(Find(siteId)?.Hostnames ?? []);

    public SiteThemes? ThemesOf(Guid? siteId)
        => Find(siteId) is { } site ? new SiteThemes(site.PublicTheme, site.AdminTheme) : null;

    public SiteHostnameInfo? FindHostname(string hostname)
    {
        ArgumentNullException.ThrowIfNull(hostname);
        return Current().Hostnames.GetValueOrDefault(hostname);
    }

    public void Invalidate() => Interlocked.Increment(ref _generation);

    private SiteDTO? Find(Guid? siteId) => siteId is { } id ? Current().ById.GetValueOrDefault(id) : null;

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
            finally
            {
                _loading = false;
            }
        }
    }

    private Snapshot? Fresh()
        => _snapshot is { } snapshot
           && snapshot.Generation == Interlocked.Read(ref _generation)
           && _time.GetUtcNow() < snapshot.StaleAt
            ? snapshot
            : null;

    private Snapshot Load()
    {
        // Read before the queries: a change made while they run leaves the snapshot stale on arrival.
        var generation = Interlocked.Read(ref _generation);
        var failed = false;
        foreach (var tenant in _served)
        {
            try
            {
                _known[tenant.TenantId] = LoadTenant(tenant);
            }
            catch (Exception ex)
            {
                failed = true;
                Serilog.Log.ForContext<IsolatedSiteRegistry>().Warning(ex,
                    "The sites of tenant {TenantId} can't be read from its database; its last known ones are used, if any.", tenant.TenantId);
            }
        }

        var sites = _served.SelectMany(t => _known.GetValueOrDefault(t.TenantId, Known.Nothing).Sites)
            .OrderByDescending(s => s.IsDefault).ThenBy(s => s.Name, StringComparer.Ordinal).ThenBy(s => s.Id).ToList();
        var hostnames = new Dictionary<string, SiteHostnameInfo>(StringComparer.Ordinal);
        foreach (var hostname in sites.SelectMany(s => s.Hostnames))
        {
            if (!hostnames.TryAdd(hostname.Hostname, new SiteHostnameInfo(hostname.SiteId, hostname.Kind)))
                Serilog.Log.ForContext<IsolatedSiteRegistry>().Warning(
                    "Host name '{Hostname}' belongs to more than one served site; site {SiteId} does not get it.", hostname.Hostname, hostname.SiteId);
        }

        return new Snapshot(sites, sites.ToDictionary(s => s.Id), hostnames,
            _served.Select(t => t.TenantId).Where(id => _known.GetValueOrDefault(id) is { Sites.Count: > 0, Disabled: false }).ToList(),
            _time.GetUtcNow() + (failed ? RetryInterval : TimeToLive), generation);
    }

    /// <summary>A tenant and its sites, without those this host is told not to serve.</summary>
    private Known LoadTenant(TenancyOptions.ServedTenant tenant)
    {
        using var context = _open(tenant.ConnectionString);
        var sites = context.Sites.AsNoTracking().Include(s => s.Hostnames).Include(s => s.Cultures)
            .Where(s => s.TenantId == tenant.TenantId).ToList();
        var disabled = context.SiteSettings.Any(s => s.Key == SiteSettingKeys.TenantDisabled && s.ScopeId == tenant.TenantId);
        return new Known(tenant.Sites is { Count: > 0 } served ? sites.Where(s => served.Contains(s.Id)).ToList() : sites, disabled);
    }
}
