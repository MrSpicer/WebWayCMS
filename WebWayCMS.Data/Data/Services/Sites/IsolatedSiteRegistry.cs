using System.Diagnostics.CodeAnalysis;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;

namespace WebWayCMS.Data.Services.Sites;

/// <summary>In isolated render mode: the site catalog cache built from the served tenants' mirrors (no catalog connection).</summary>
[ExcludeFromCodeCoverage]
public sealed class IsolatedSiteRegistry : ISiteRegistry
{
    public static readonly TimeSpan TimeToLive = TimeSpan.FromSeconds(60);
    private readonly IOptions<WebWayCMS.TenancyOptions> _options;
    private readonly TimeProvider _time;
    private readonly object _gate = new();
    private volatile Snapshot? _snapshot;
    private long _generation;

    private sealed record Snapshot(
        Guid? DefaultSiteId, IReadOnlyList<Guid> SiteIds,
        IReadOnlyDictionary<Guid, IReadOnlyList<SiteCultureInfo>> Cultures,
        IReadOnlyDictionary<string, SiteHostnameInfo> Hostnames, bool UsesHostnameKinds,
        Guid? DefaultTenantId, IReadOnlyList<Guid> TenantIds, IReadOnlyDictionary<Guid, Guid> TenantOfSite,
        IReadOnlyDictionary<Guid, string> PrimaryHostnames, DateTimeOffset LoadedAt, long Generation);

    public IsolatedSiteRegistry(IOptions<WebWayCMS.TenancyOptions> options, TimeProvider? time = null)
    {
        _options = options ?? throw new ArgumentNullException(nameof(options));
        _time = time ?? TimeProvider.System;
    }

    public Guid? DefaultSiteId => Current().DefaultSiteId;
    public IReadOnlyList<Guid> SiteIds => Current().SiteIds;
    public bool UsesHostnameKinds => Current().UsesHostnameKinds;
    public Guid? DefaultTenantId => Current().DefaultTenantId;
    public IReadOnlyList<Guid> TenantIds => Current().TenantIds;
    public Guid? TenantOfSite(Guid? siteId) => siteId is { } id && Current().TenantOfSite.TryGetValue(id, out var t) ? t : null;
    public IReadOnlyList<Guid> SiteIdsOfTenant(Guid tenantId) => Current().SiteIds.Where(id => TenantOfSite(id) == tenantId).ToList();
    public IReadOnlyList<SiteCultureInfo> CulturesOf(Guid? siteId) => siteId is { } id && Current().Cultures.TryGetValue(id, out var c) ? c : [];
    public string? PrimaryHostname(Guid? siteId) => siteId is { } id && Current().PrimaryHostnames.TryGetValue(id, out var h) ? h : null;
    public SiteHostnameInfo? FindHostname(string hostname) => Current().Hostnames.GetValueOrDefault(hostname);
    public void Invalidate() => Interlocked.Increment(ref _generation);

    private Snapshot Current()
    {
        if (_snapshot is { } existing && existing.Generation == Interlocked.Read(ref _generation)
            && _time.GetUtcNow() - existing.LoadedAt < TimeToLive)
            return existing;
        lock (_gate)
        {
            if (_snapshot is { } fresh && fresh.Generation == Interlocked.Read(ref _generation)
                && _time.GetUtcNow() - fresh.LoadedAt < TimeToLive)
                return fresh;
            try
            {
                return _snapshot = Load();
            }
            catch (Exception ex)
            {
                Serilog.Log.ForContext<IsolatedSiteRegistry>().Warning(ex, "Failed to load the isolated site mirrors; the last known ones are used.");
                return _snapshot ?? Empty();
            }
        }
    }

    private Snapshot Empty()
        => new(null, [], new Dictionary<Guid, IReadOnlyList<SiteCultureInfo>>(), new Dictionary<string, SiteHostnameInfo>(),
            false, null, [], new Dictionary<Guid, Guid>(), new Dictionary<Guid, string>(), _time.GetUtcNow(), 0);

    private Snapshot Load()
    {
        var generation = Interlocked.Read(ref _generation);
        var served = _options.Value.Tenants;
        var sites = new List<SiteDTO>();
        var hostnames = new List<SiteHostnameDTO>();
        var cultures = new List<SiteCultureDTO>();
        var tenantIds = new List<Guid>();
        foreach (var tenant in served)
        {
            if (tenant.ConnectionString.Length == 0)
                continue;
            using var context = new CatalogDbContext(new DbContextOptionsBuilder<CatalogDbContext>().UseNpgsql(tenant.ConnectionString).Options);
            var tenantSites = context.Sites.AsNoTracking().Include(s => s.Hostnames).Include(s => s.Cultures).ToList();
            if (tenant.Sites is { Count: > 0 } allowed)
                tenantSites = tenantSites.Where(s => allowed.Contains(s.Id)).ToList();
            if (tenantSites.Count == 0)
                continue;
            tenantIds.Add(tenant.TenantId);
            sites.AddRange(tenantSites);
            hostnames.AddRange(tenantSites.SelectMany(s => s.Hostnames));
            cultures.AddRange(tenantSites.SelectMany(s => s.Cultures));
            foreach (var site in tenantSites)
                site.TenantId = tenant.TenantId;
        }
        var ordered = sites.OrderByDescending(s => s.IsDefault).ThenBy(s => s.Name).ThenBy(s => s.Id).ToList();
        return new Snapshot(
            ordered.Where(s => s.IsDefault).Select(s => (Guid?)s.Id).FirstOrDefault() ?? ordered.Select(s => (Guid?)s.Id).FirstOrDefault(),
            ordered.Select(s => s.Id).ToList(),
            cultures.GroupBy(c => c.SiteId).ToDictionary(g => g.Key, g => (IReadOnlyList<SiteCultureInfo>)g
                .OrderByDescending(c => c.IsDefault).ThenBy(c => c.Order).Select(c => new SiteCultureInfo(c.Culture, c.IsDefault, c.Order, c.IsPublic)).ToList()),
            hostnames.ToDictionary(h => h.Hostname, h => new SiteHostnameInfo(h.SiteId, h.Kind), StringComparer.Ordinal),
            hostnames.Any(h => h.Kind != SiteHostnameKind.Both),
            ordered.Where(s => s.IsDefault).Select(s => (Guid?)s.TenantId).FirstOrDefault() ?? tenantIds.FirstOrDefault(),
            tenantIds,
            ordered.ToDictionary(s => s.Id, s => s.TenantId),
            hostnames.GroupBy(h => h.SiteId).ToDictionary(g => g.Key,
                g => g.OrderByDescending(h => h.IsPrimary).ThenBy(h => h.Hostname, StringComparer.Ordinal).First().Hostname),
            _time.GetUtcNow(), generation);
    }
}
