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

    private sealed record Snapshot(
        Guid? DefaultSiteId,
        IReadOnlyList<Guid> SiteIds,
        IReadOnlyDictionary<Guid, IReadOnlyList<SiteCultureInfo>> Cultures,
        IReadOnlyDictionary<string, SiteHostnameInfo> Hostnames,
        bool UsesHostnameKinds,
        DateTimeOffset LoadedAt,
        long Generation);

    public SiteRegistry(IServiceScopeFactory scopeFactory, TimeProvider? time = null)
    {
        _scopeFactory = scopeFactory ?? throw new ArgumentNullException(nameof(scopeFactory));
        _time = time ?? TimeProvider.System;
    }

    public Guid? DefaultSiteId => Current().DefaultSiteId;

    public IReadOnlyList<Guid> SiteIds => Current().SiteIds;

    public bool UsesHostnameKinds => Current().UsesHostnameKinds;

    public IReadOnlyList<SiteCultureInfo> CulturesOf(Guid? siteId)
        => siteId is { } id && Current().Cultures.TryGetValue(id, out var cultures) ? cultures : [];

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

            try
            {
                return _snapshot = Load();
            }
            catch (Exception ex) when (_snapshot is { DefaultSiteId: not null })
            {
                Serilog.Log.ForContext<SiteRegistry>().Warning(ex, "Failed to reload the sites from the database; the last known ones are used.");
                return _snapshot;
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
        var context = scope.ServiceProvider.GetRequiredService<CmsDbContext>();
        var sites = context.Set<SiteDTO>().AsNoTracking()
            .OrderByDescending(s => s.IsDefault).ThenBy(s => s.Name).ThenBy(s => s.Id)
            .Select(s => new { s.Id, s.IsDefault })
            .ToList();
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
            _time.GetUtcNow(),
            generation);
    }
}
